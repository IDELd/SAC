using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Timers;
using SAC.Config;

namespace SAC.Services
{
    /// <summary>
    /// Показывает игроку окно согласия на сбор логов/видео для обучения SAC/SACnet.
    ///
    /// ВАЖНО (фикс краша NullReferenceException в CenterHtmlMenuInstance.RemoveOnTickListener):
    /// раньше RequestConsent вызывался из EventPlayerConnectFull. Проблема в том, что в этот
    /// момент игрок формально уже "подключён" с точки зрения события, но у CS# ещё не готова
    /// инфраструктура пер-игрового tick-листенера для HTML-меню (SIGNONSTATE ещё не дошёл до
    /// полного FULL) — попытка зарегистрировать меню в этот момент падает. Плюс: если игрок
    /// вызывает !sac_report, пока уже открыто окно согласия, CS# не умеет открыть второе меню
    /// поверх первого и тоже падает.
    ///
    /// Решение:
    /// 1) Меню теперь запрашивается не из OnPlayerConnectFull, а из EventPlayerSpawn (первый
    ///    спавн после подключения) с задержкой ~1 секунда через таймер плагина — к этому моменту
    ///    клиент гарантированно полностью загружен и стабильно принимает HTML-меню.
    /// 2) Перед открытием ЛЮБОГО меню: проверяем что игрок валиден, не бот, действительно
    ///    в состоянии PlayerConnectedState.Connected, и принудительно закрываем
    ///    предыдущее активное меню через MenuManager.CloseActiveMenu.
    /// 3) Всё обёрнуто в try/catch — падение открытия меню не должно ронять весь колбэк
    ///    и блокировать остальную логику SACPlugin в этом тике/событии.
    /// </summary>
    public class ConsentService
    {
        private readonly SacConfig _config;
        private readonly HashSet<ulong> _declinedThisSession = new();
        private readonly HashSet<ulong> _consentedThisSession = new();

        // Игроку показываем окно согласия только один раз за сессию подключения — иначе
        // при каждом новом спавне (каждый раунд) оно открывалось бы заново поверх старого.
        private readonly HashSet<ulong> _promptedThisSession = new();

        private const string ConsentText =
            "Продолжая играть на этом сервере, вы принимаете то,<br/>" +
            "что логи/видео вашей игры будут собираться для обучения<br/>" +
            "наших дальнейших античитов семейства SAC и SACnet!";

        // Таймеры в CounterStrikeSharp добавляются через метод экземпляра плагина (BasePlugin.AddTimer).
        private readonly BasePlugin _plugin;

        public ConsentService(BasePlugin plugin, SacConfig config)
        {
            _plugin = plugin;
            _config = config;
        }

        /// <summary>
        /// Планирует показ окна согласия через ~1 секунду после вызова (см. класс-докстринг,
        /// почему не сразу). Вызывается из SACPlugin.OnPlayerSpawn, а не из OnPlayerConnectFull.
        /// Повторные вызовы для игрока, которому уже показывали окно в этой сессии, игнорируются.
        /// </summary>
        public void RequestConsent(CCSPlayerController player)
        {
            if (player == null || !player.IsValid || player.IsBot) return;

            var steamId = player.SteamID;

            if (!_config.ConsentRequired)
            {
                _consentedThisSession.Add(steamId);
                return;
            }

            if (_promptedThisSession.Contains(steamId) || _consentedThisSession.Contains(steamId) ||
                _declinedThisSession.Contains(steamId))
            {
                return;
            }

            _promptedThisSession.Add(steamId);

            _plugin.AddTimer(1.0f, () => ShowConsentMenuSafe(steamId));
        }

        /// <summary>
        /// Проверяет, отказался ли игрок от согласия (используется, чтобы не пускать его дальше).
        /// </summary>
        public bool HasDeclined(ulong steamId) => _declinedThisSession.Contains(steamId);

        public bool HasConsented(ulong steamId) => _consentedThisSession.Contains(steamId);

        /// <summary>
        /// Сбрасывает состояние согласия при отключении игрока — при переподключении окно покажется снова.
        /// </summary>
        public void ClearOnDisconnect(ulong steamId)
        {
            _declinedThisSession.Remove(steamId);
            _consentedThisSession.Remove(steamId);
            _promptedThisSession.Remove(steamId);
        }

        private void ShowConsentMenuSafe(ulong steamId)
        {
            try
            {
                // Игрок ищется заново по SteamID, а не захватывается напрямую в замыкании таймера:
                // за прошедшую секунду он мог отключиться, и работать со старой ссылкой небезопасно.
                var player = Utilities.GetPlayers()
                    .FirstOrDefault(p => p is { IsValid: true, IsBot: false } && p.SteamID == steamId);

                if (player == null) return;
                if (player.Connected != PlayerConnectedState.Connected) return;

                // Если к этому моменту у игрока уже что-то открыто (например, он успел вызвать
                // !sac_report раньше, чем сработал этот таймер) — закрываем это меню первым.
                MenuManager.CloseActiveMenu(player);

                var menu = new CenterHtmlMenu("Соглашение SAC");
                menu.AddMenuOption("Согласиться", (p, option) => OnConsentAccepted(p));
                menu.AddMenuOption("Отказать", (p, option) => OnConsentDeclined(p));

                player.PrintToCenterHtml(ConsentText);
                MenuManager.OpenCenterHtmlMenu(null, player, menu);
            }
            catch (Exception ex)
            {
                // Не даём сбою открытия меню уронить остальную логику плагина.
                Server.PrintToConsole($"[SAC] Ошибка открытия окна согласия (SteamID {steamId}): {ex.Message}");
            }
        }

        private void OnConsentAccepted(CCSPlayerController player)
        {
            _consentedThisSession.Add(player.SteamID);
        }

        private void OnConsentDeclined(CCSPlayerController player)
        {
            _declinedThisSession.Add(player.SteamID);

            var secondsLeft = _config.ConsentKickDelaySeconds;
            ShowCountdown(player, secondsLeft);

            var ticksLeft = secondsLeft;
            var steamId = player.SteamID;
            // Тип таймера указан явно (полное имя), чтобы избежать неоднозначности
            // с System.Threading.Timer при наличии ImplicitUsings.
            CounterStrikeSharp.API.Modules.Timers.Timer? countdownTimer = null;

            countdownTimer = _plugin.AddTimer(1.0f, () =>
            {
                ticksLeft -= 1;

                var current = Utilities.GetPlayers().FirstOrDefault(p => p.IsValid && p.SteamID == steamId);
                if (current == null)
                {
                    countdownTimer?.Kill();
                    return;
                }

                if (ticksLeft <= 0)
                {
                    Server.ExecuteCommand($"kickid {current.UserId} \"[SAC] Вы отказались от сбора данных\"");
                    countdownTimer?.Kill();
                }
                else
                {
                    ShowCountdown(current, ticksLeft);
                }
            }, TimerFlags.REPEAT);
        }

        private void ShowCountdown(CCSPlayerController player, int secondsLeft)
        {
            player.PrintToCenterHtml($"Вы будете кикнуты с сервере через: {secondsLeft} секунд!");
        }
    }
}
