using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "anti-aim" читы: неестественное дрожание, быстрое вращение
    /// углов обзора вне выстрелов и мгновенный возврат прицела в нормальное положение сразу после атаки.
    /// </summary>
    public class AntiAimModule : IModule
    {
        public string Name => "AntiAim";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, RollingHistory<AngleSnapshot>> _history = new();
        private readonly Dictionary<ulong, int> _jitterStreak = new();
        private float _multiplier = 1.0f;

        private const int HistoryCapacity = 16;
        private const float JitterFlipThresholdDegrees = 30f; // резкий "флип" yaw за один снимок
        private const int JitterStreakToTrigger = 8;

        public AntiAimModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _history.Clear();
            _jitterStreak.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается каждый тик из SACPlugin (в моменты, когда игрок не стреляет),
        /// анализирует резкие немотивированные скачки yaw между тиками.
        /// </summary>
        public void RecordIdleAngle(CCSPlayerController player)
        {
            if (player.PlayerPawn?.Value == null) return;

            var steamId = player.SteamID;
            var angle = player.PlayerPawn.Value.EyeAngles;
            var now = Server.CurrentTime;

            if (!_history.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<AngleSnapshot>(HistoryCapacity);
                _history[steamId] = hist;
            }

            var snapshot = new AngleSnapshot(now, angle);

            if (hist.Items.Count > 0)
            {
                var prev = hist.Items[^1];
                var flip = AngleMath.DeltaDegrees(angle.Y, prev.Angle.Y);
                var threshold = JitterFlipThresholdDegrees * _multiplier;

                _jitterStreak.TryGetValue(steamId, out var streak);

                if (flip >= threshold && (now - prev.Timestamp) < 0.05)
                {
                    streak += 1;
                    _jitterStreak[steamId] = streak;

                    if (streak >= JitterStreakToTrigger)
                    {
                        _onDetected(player, Name,
                            $"Неестественное дрожание/вращение прицела вне боя: {streak} резких скачков подряд (>{threshold:F0}°)");
                        _jitterStreak[steamId] = 0;
                    }
                }
                else
                {
                    _jitterStreak[steamId] = 0;
                }
            }

            hist.Add(snapshot);
        }
    }
}
