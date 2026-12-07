using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Анализирует движение игрока в воздухе. Скрипты автострейфа удерживают
    /// скорость почти идеально стабильной на всём протяжении прыжка,
    /// в отличие от человека, у которого скорость естественно "гуляет".
    /// </summary>
    public class AutoStrafeModule : IModule
    {
        public string Name => "AutoStrafe";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, RollingHistory<MovementSnapshot>> _airHistory = new();
        private float _multiplier = 1.0f;

        private const int HistoryCapacity = 64;
        private const float MaxSpeedVarianceRatio = 0.015f; // допустимая относительная дисперсия скорости

        public AutoStrafeModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _airHistory.Clear();

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается каждый тик из SACPlugin для игроков, находящихся в воздухе.
        /// </summary>
        public void RecordAirMovement(CCSPlayerController player, MovementSnapshot snapshot)
        {
            var steamId = player.SteamID;

            if (snapshot.OnGround)
            {
                if (_airHistory.TryGetValue(steamId, out var landedHist) && landedHist.Items.Count > 10)
                {
                    AnalyzeStability(player, landedHist);
                }
                _airHistory.Remove(steamId);
                return;
            }

            if (!_airHistory.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<MovementSnapshot>(HistoryCapacity);
                _airHistory[steamId] = hist;
            }

            hist.Add(snapshot);
        }

        private void AnalyzeStability(CCSPlayerController player, RollingHistory<MovementSnapshot> hist)
        {
            var speeds = hist.Items.Select(s => Math.Sqrt(s.Velocity.X * s.Velocity.X + s.Velocity.Y * s.Velocity.Y)).ToList();
            var mean = speeds.Average();
            if (mean < 50) return; // слишком медленное движение, не показательно

            var variance = speeds.Sum(s => (s - mean) * (s - mean)) / speeds.Count;
            var relativeVariance = variance / (mean * mean);

            var threshold = MaxSpeedVarianceRatio * _multiplier;

            if (relativeVariance <= threshold)
            {
                _onDetected(player, Name,
                    $"Аномально стабильное сохранение скорости в воздухе: отн. дисперсия {relativeVariance:F4} (порог {threshold:F4})");
            }
        }
    }
}
