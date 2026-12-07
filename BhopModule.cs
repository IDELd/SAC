using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует скриптовый bunny-hop двумя способами:
    /// 1) слишком малое время между приземлением и следующим прыжком
    ///    (человек физически не успевает нажать так быстро и стабильно);
    /// 2) аномальное сохранение горизонтальной скорости через приземление —
    ///    легитимный бхоп у живого игрока почти всегда немного "проседает" по скорости
    ///    из-за неидеального таймингa страйфа, скрипт же удерживает её почти без потерь.
    ///
    /// ВАЖНО: раньше методы OnLanding/OnJumpPressed были написаны, но нигде не вызывались
    /// из SACPlugin — модуль физически не мог сработать. Теперь он подключается через
    /// per-tick подписку SACPlugin (RegisterListener&lt;Listeners.OnTick&gt;), которая
    /// отслеживает переходы флага FL_ONGROUND у каждого живого игрока.
    /// </summary>
    public class BhopModule : IModule
    {
        public string Name => "Bhop";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;

        private readonly Dictionary<ulong, double> _lastLandingTime = new();
        private readonly Dictionary<ulong, bool> _wasOnGround = new();
        private readonly Dictionary<ulong, float> _lastGroundSpeed = new();
        private readonly Dictionary<ulong, int> _suspiciousStreak = new();

        private float _multiplier = 1.0f;

        // Порог горизонтальной скорости (юниты/с), выше которого "идеальное" сохранение
        // скорости через приземление считается подозрительным. Обычный бег в CS2 — ~250 u/s,
        // реальный бхоп-скилл разгоняется заметно выше.
        private const float SuspiciousSpeedThreshold = 250f;

        // Насколько малой должна быть потеря скорости на приземлении (в долях), чтобы это
        // считалось подозрительным (скрипты держат скорость почти идеально, люди — нет).
        private const float MaxAllowedSpeedLossRatio = 0.03f;

        public BhopModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _lastLandingTime.Clear();
            _wasOnGround.Clear();
            _lastGroundSpeed.Clear();
            _suspiciousStreak.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin каждый тик (либо раз в несколько тиков) для каждого живого,
        /// не бота, игрока. Отслеживает переходы FL_ONGROUND и оценивает тайминг/скорость.
        /// </summary>
        public void OnTick(CCSPlayerController player, CCSPlayerPawn pawn)
        {
            // Боты прыгают по AI-логике сервера — не человеческий и не читерский паттерн,
            // банить их нельзя ни при каких условиях.
            if (player == null || !player.IsValid || player.IsBot) return;
            if (pawn == null || !pawn.IsValid || pawn.Health <= 0) return;

            var steamId = player.SteamID;
            var onGround = IsOnGround(pawn);
            _wasOnGround.TryGetValue(steamId, out var wasOnGround);

            var velocity = pawn.AbsVelocity;
            var horizontalSpeed = velocity == null
                ? 0f
                : MathF.Sqrt(velocity.X * velocity.X + velocity.Y * velocity.Y);

            if (onGround && !wasOnGround)
            {
                // Переход "в воздухе -> на земле" = приземление.
                OnLanding(player, horizontalSpeed);
            }
            else if (!onGround && wasOnGround)
            {
                // Переход "на земле -> в воздухе" = прыжок начался.
                OnJumpStarted(player);
            }

            _wasOnGround[steamId] = onGround;
        }

        private void OnLanding(CCSPlayerController player, float horizontalSpeed)
        {
            var steamId = player.SteamID;
            _lastLandingTime[steamId] = Server.CurrentTime;

            // Сравниваем скорость на этом приземлении со скоростью на предыдущем контакте
            // с землёй: если она почти не упала, а абсолютное значение уже выше порога — подозрительно.
            if (_lastGroundSpeed.TryGetValue(steamId, out var previousSpeed) &&
                previousSpeed >= SuspiciousSpeedThreshold && horizontalSpeed >= SuspiciousSpeedThreshold)
            {
                var loss = previousSpeed <= 0.001f ? 1f : Math.Abs(previousSpeed - horizontalSpeed) / previousSpeed;
                var allowedLoss = MaxAllowedSpeedLossRatio * _multiplier;

                if (loss <= allowedLoss)
                {
                    RegisterStrike(player,
                        $"аномальное сохранение скорости через приземление: {previousSpeed:F0} → {horizontalSpeed:F0} u/s " +
                        $"(потеря {loss:P1}, допустимо ≤ {allowedLoss:P1})");
                }
            }

            _lastGroundSpeed[steamId] = horizontalSpeed;
        }

        private void OnJumpStarted(CCSPlayerController player)
        {
            var steamId = player.SteamID;
            if (!_lastLandingTime.TryGetValue(steamId, out var landingTime)) return;

            var delta = Server.CurrentTime - landingTime;
            var tolerance = _config.BhopTimingTolerance * _multiplier;

            if (delta <= tolerance)
            {
                RegisterStrike(player,
                    $"прыжок через {delta * 1000:F1} мс после приземления (порог {tolerance * 1000:F0} мс)");
            }
        }

        private void RegisterStrike(CCSPlayerController player, string reason)
        {
            var steamId = player.SteamID;
            _suspiciousStreak.TryGetValue(steamId, out var streak);
            streak += 1;
            _suspiciousStreak[steamId] = streak;

            var required = Math.Max(1, _config.DetectionStrikesRequired);

            if (streak < required)
            {
                Server.PrintToConsole($"[SAC] [Bhop] {player.PlayerName}: {reason} (страйк {streak}/{required})");
                return;
            }

            _onDetected(player, Name, $"Скриптовый bhop подтверждён {streak} срабатываниями подряд. Последнее: {reason}");
            _suspiciousStreak[steamId] = 0;
        }

        private static bool IsOnGround(CCSPlayerPawn pawn)
        {
            // Флаг FL_ONGROUND соответствует биту 1 в поле Flags.
            return ((int)pawn.Flags & 1) != 0;
        }
    }
}
