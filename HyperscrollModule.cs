using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "гиперскролл" — устройства/скрипты, генерирующие аномально
    /// быстрые серии нажатий прыжка (эмуляция колеса мыши на прыжок) при приземлении.
    /// </summary>
    public class HyperscrollModule : IModule
    {
        public string Name => "Hyperscroll";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, RollingHistory<double>> _jumpTimestamps = new();
        private float _multiplier = 1.0f;

        private const int WindowSize = 6;
        private const double MinIntervalSeconds = 0.06; // ~16.6 нажатий в секунду

        public HyperscrollModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _jumpTimestamps.Clear();

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin при каждом нажатии кнопки прыжка.
        /// </summary>
        public void OnJumpButtonPressed(CCSPlayerController player)
        {
            var steamId = player.SteamID;
            if (!_jumpTimestamps.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<double>(WindowSize);
                _jumpTimestamps[steamId] = hist;
            }

            hist.Add(Server.CurrentTime);

            if (hist.Items.Count < WindowSize) return;

            var minInterval = MinIntervalSeconds * _multiplier;
            var allTooFast = true;

            for (int i = 1; i < hist.Items.Count; i++)
            {
                var interval = hist.Items[i] - hist.Items[i - 1];
                if (interval > minInterval)
                {
                    allTooFast = false;
                    break;
                }
            }

            if (allTooFast)
            {
                var totalSpan = hist.Items[^1] - hist.Items[0];
                var rate = (WindowSize - 1) / Math.Max(totalSpan, 0.0001);
                _onDetected(player, Name,
                    $"Аномально частые вводы прыжка: {rate:F1} нажатий/с на серии из {WindowSize}");
                hist.Clear();
            }
        }
    }
}
