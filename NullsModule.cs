using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "nulls" — переключение противоположных направлений движения
    /// (например A и D одновременно/поочерёдно) со стабильным машинным таймингом,
    /// используемое читами для манипуляции хитбоксами.
    /// </summary>
    public class NullsModule : IModule
    {
        public string Name => "Nulls";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, RollingHistory<double>> _switchIntervals = new();
        private readonly Dictionary<ulong, (bool left, bool right, double lastSwitchTime)> _lastState = new();
        private float _multiplier = 1.0f;

        private const int RequiredSamples = 10;
        private const double MaxIntervalStdDevSeconds = 0.01;

        public NullsModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _switchIntervals.Clear();
            _lastState.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается каждый тик из SACPlugin с текущим состоянием клавиш движения влево/вправо.
        /// </summary>
        public void OnMoveInput(CCSPlayerController player, bool moveLeft, bool moveRight)
        {
            var steamId = player.SteamID;
            var now = Server.CurrentTime;

            if (!_lastState.TryGetValue(steamId, out var last))
            {
                _lastState[steamId] = (moveLeft, moveRight, now);
                return;
            }

            // Одновременное противоположное направление — явный признак "nulls"
            bool switched = (last.left != moveLeft) || (last.right != moveRight);
            if (!switched)
            {
                return;
            }

            var interval = now - last.lastSwitchTime;
            _lastState[steamId] = (moveLeft, moveRight, now);

            if (!_switchIntervals.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<double>(RequiredSamples);
                _switchIntervals[steamId] = hist;
            }
            hist.Add(interval);

            if (hist.Items.Count < RequiredSamples) return;

            var mean = hist.Items.Average();
            var variance = hist.Items.Sum(v => (v - mean) * (v - mean)) / hist.Items.Count;
            var stdDev = Math.Sqrt(variance);

            var threshold = MaxIntervalStdDevSeconds * _multiplier;

            if (stdDev <= threshold && mean < 0.3)
            {
                _onDetected(player, Name,
                    $"Стабильные машинные переключения направления движения: ст.откл. {stdDev * 1000:F1} мс (порог {threshold * 1000:F1} мс)");
                hist.Clear();
            }
        }
    }
}
