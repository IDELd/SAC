using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using SAC.Config;

namespace SAC.Services
{
    /// <summary>
    /// Обрабатывает жалобы на игроков из двух источников: игровой чат (!sac_report)
    /// и Telegram-бот (через HTTP). При накоплении достаточного числа уникальных
    /// источников жалоб на одного игрока запускает массовую проверку.
    /// </summary>
    public class ReportService
    {
        private readonly SacConfig _config;
        private readonly ChatService _chatService;
        private readonly MassCheckService _massCheckService;

        // targetSteamId -> (набор уникальных источников, время последней жалобы)
        private readonly Dictionary<ulong, (HashSet<string> sources, DateTime windowStart, string targetName)> _reports = new();
        private readonly object _lock = new();

        public ReportService(SacConfig config, ChatService chatService, MassCheckService massCheckService)
        {
            _config = config;
            _chatService = chatService;
            _massCheckService = massCheckService;
        }

        /// <summary>
        /// Регистрирует жалобу от указанного источника. Источник задаётся строкой вида
        /// "ingame:<steamid>" для внутриигровых жалоб или "tg:<tg_user_id>" для Telegram.
        /// </summary>
        public void RegisterReport(ulong targetSteamId, string targetName, string sourceId, string reason)
        {
            lock (_lock)
            {
                var now = DateTime.UtcNow;

                if (!_reports.TryGetValue(targetSteamId, out var entry) ||
                    (now - entry.windowStart).TotalSeconds > _config.ReportWindowSeconds)
                {
                    entry = (new HashSet<string>(), now, targetName);
                }

                entry.sources.Add(sourceId);
                entry.targetName = targetName;
                _reports[targetSteamId] = entry;

                _chatService.PrintReportReceived(targetName);

                if (entry.sources.Count >= _config.ReportsForMassCheck)
                {
                    _massCheckService.Trigger(targetSteamId, targetName);
                    _reports.Remove(targetSteamId);
                }
            }
        }

        /// <summary>
        /// Открывает игровое меню жалобы: сначала список противников, затем причина жалобы.
        ///
        /// Тот же класс крашей, что и в ConsentService: если у игрока уже открыто меню
        /// (например, он повторно вызвал !sac_report, не закрыв предыдущее), CS# падает
        /// с NullReferenceException внутри CenterHtmlMenuInstance при попытке создать второе.
        /// Поэтому перед открытием: 1) проверяем, что игрок валиден, не бот и полностью
        /// подключён (Connected == PlayerConnected); 2) принудительно закрываем текущее
        /// активное меню через MenuManager.CloseActiveMenu; 3) оборачиваем всё в try/catch,
        /// чтобы сбой открытия меню не ронял обработчик команды целиком.
        /// </summary>
        public void OpenReportMenu(CCSPlayerController reporter)
        {
            try
            {
                if (reporter == null || !reporter.IsValid || reporter.IsBot) return;
                if (reporter.Connected != PlayerConnectedState.Connected) return;

                // Закрываем любое ранее открытое меню этого игрока — CS# не умеет
                // корректно заменять активное меню новым "поверх" старого.
                MenuManager.CloseActiveMenu(reporter);

                var opponents = Utilities.GetPlayers()
                    .Where(p => p is { IsValid: true, IsBot: false } &&
                                p.SteamID != reporter.SteamID &&
                                p.TeamNum != reporter.TeamNum &&
                                p.TeamNum > 1)
                    .ToList();

                var targetMenu = new CenterHtmlMenu("Кого вы хотите пожаловать?");

                foreach (var opponent in opponents)
                {
                    targetMenu.AddMenuOption(opponent.PlayerName, (player, option) =>
                    {
                        OpenReasonMenu(player, opponent);
                    });
                }

                MenuManager.OpenCenterHtmlMenu(null, reporter, targetMenu);
            }
            catch (Exception ex)
            {
                Server.PrintToConsole($"[SAC] Ошибка открытия меню жалобы для {reporter?.PlayerName}: {ex.Message}");
            }
        }

        private void OpenReasonMenu(CCSPlayerController reporter, CCSPlayerController target)
        {
            try
            {
                if (reporter == null || !reporter.IsValid || reporter.IsBot) return;
                if (reporter.Connected != PlayerConnectedState.Connected) return;

                MenuManager.CloseActiveMenu(reporter);

                var reasonMenu = new CenterHtmlMenu($"Причина жалобы на {target.PlayerName}");

                string[] reasons = { "Aimbot", "Wallhack", "Triggerbot", "Other" };
                foreach (var reason in reasons)
                {
                    reasonMenu.AddMenuOption(reason, (player, option) =>
                    {
                        RegisterReport(target.SteamID, target.PlayerName, $"ingame:{player.SteamID}", reason);
                    });
                }

                MenuManager.OpenCenterHtmlMenu(null, reporter, reasonMenu);
            }
            catch (Exception ex)
            {
                Server.PrintToConsole($"[SAC] Ошибка открытия меню причины жалобы для {reporter?.PlayerName}: {ex.Message}");
            }
        }
    }
}
