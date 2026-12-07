using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "double tap" — два последовательных выстрела из одного оружия
    /// с интервалом меньше физически возможного темпа стрельбы ЭТОГО КОНКРЕТНОГО оружия.
    ///
    /// Раньше здесь был один общий порог 80 мс для всех стволов — из-за этого детектор
    /// не срабатывал на медленных (AK-47 100 мс, M4 90 мс, AWP 1460 мс — все выше 80 мс,
    /// то есть под порог не попадали вовсе), но ложно срабатывал на быстрых (P90 66 мс,
    /// Negev 60 мс, M249 80 мс — их честный минимум лежит НИЖЕ старого порога, поэтому
    /// каждый нормальный игрок на этом оружии рано или поздно "спотыкался" о порог,
    /// особенно при просадках FPS/пинга сервера). Теперь порог — своя величина под каждое
    /// оружие (см. SacConfig.WeaponDoubleTapThresholdMs), взятая с запасом 10-15% ниже
    /// паспортного минимального интервала оружия.
    /// </summary>
    public class DoubleTapModule : IModule
    {
        public string Name => "DoubleTap";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, (string weapon, double time, int serverTick)> _lastShot = new();

        // N-подтверждение: срабатывание детектора по игроку в течение текущего раунда.
        // Один "быстрый" выстрел ещё ничего не доказывает (лаг, разовый сетевой артефакт) —
        // событие уходит наверх в _onDetected только после N подряд идущих аномалий.
        private readonly Dictionary<ulong, int> _strikes = new();

        private float _multiplier = 1.0f;

        public DoubleTapModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _lastShot.Clear();
            // Счётчик срабатываний сбрасывается каждый раунд — это и есть "N подряд
            // в течение одного раунда", а не накопление за весь матч.
            _strikes.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
            // Боты стреляют по серверной AI-логике с интервалами, которые не отражают
            // человеческий/читерский паттерн — их нельзя банить ни при каких условиях.
            if (player == null || !player.IsValid || player.IsBot) return;

            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.Health <= 0) return;

            var steamId = player.SteamID;
            var weapon = @event.Weapon ?? "unknown";
            var now = Server.CurrentTime;
            var tick = Server.TickCount;

            if (_lastShot.TryGetValue(steamId, out var last) && last.weapon == weapon)
            {
                var interval = now - last.time;

                // Server.TickInterval — длительность одного серверного тика (константа CS#,
                // на 64-тик сервере это 1/64 ≈ 0.015625 с). Интервал МЕНЬШЕ одного тика физически
                // не может быть надёжно измерен через Server.CurrentTime (сама точность часов
                // ограничена тиком) — такие значения (в т.ч. классические "0.0 мс" у ботов из лога)
                // не отбрасываются молча, а идут в ту же проверку по порогу оружия ниже: для
                // автоматического оружия само по себе совпадение тика — сильный сигнал, а не шум.
                var withinOneTick = interval < Server.TickInterval;

                var thresholdMs = GetThresholdMs(weapon);
                var thresholdSeconds = (thresholdMs / 1000.0) * _multiplier;

                if (interval < thresholdSeconds)
                {
                    RegisterStrike(player, weapon, interval, thresholdMs, withinOneTick);
                }
                else
                {
                    // Честный выстрел выше порога — сбрасываем накопленные страйки по этому оружию,
                    // иначе N-подтверждение можно набрать из отдельных, никак не связанных лагов.
                    _strikes[steamId] = 0;
                }
            }

            _lastShot[steamId] = (weapon, now, tick);
        }

        private void RegisterStrike(CCSPlayerController player, string weapon, double interval, int thresholdMs, bool withinOneTick)
        {
            var steamId = player.SteamID;
            _strikes.TryGetValue(steamId, out var strikes);
            strikes += 1;
            _strikes[steamId] = strikes;

            var required = Math.Max(1, _config.DetectionStrikesRequired);

            if (strikes < required)
            {
                // Ещё не набрали N подтверждений — не баним, но след в логах оставляем,
                // чтобы при разборе жалоб было видно, что происходило до бана.
                Server.PrintToConsole(
                    $"[SAC] [DoubleTap] Подозрительный интервал у {player.PlayerName}: {interval * 1000:F1} мс " +
                    $"на {weapon} (страйк {strikes}/{required}, тот же тик: {withinOneTick})");
                return;
            }

            _onDetected(player, Name,
                $"Серия из {strikes} выстрелов подряд из {weapon} с интервалом ниже порога " +
                $"{thresholdMs} мс (последний интервал {interval * 1000:F1} мс)");

            _strikes[steamId] = 0;
        }

        /// <summary>
        /// Возвращает порог (мс) для конкретного оружия из конфига, либо значение
        /// по умолчанию для оружия, не занесённого в таблицу.
        /// </summary>
        private int GetThresholdMs(string weapon)
        {
            return _config.WeaponDoubleTapThresholdMs.TryGetValue(weapon, out var ms)
                ? ms
                : _config.DoubleTapDefaultThresholdMs;
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }
    }
}
