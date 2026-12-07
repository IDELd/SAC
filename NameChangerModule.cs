using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует слишком частую смену игрового имени за короткий промежуток времени —
    /// характерный признак попыток уклониться от банов/репутации через смену ника.
    /// </summary>
    public class NameChangerModule : IModule
    {
        public string Name => "NameChanger";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, string> _lastKnownName = new();
        private readonly Dictionary<ulong, RollingHistory<double>> _changeTimestamps = new();
        private float _multiplier = 1.0f;

        private const int BaseMaxChangesPerWindow = 3;
        private const double WindowSeconds = 300.0;

        public NameChangerModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin каждый раз, когда обнаружено изменение имени игрока
        /// (например, при сравнении PlayerName между тиками или при OnPlayerConnectFull).
        /// </summary>
        public void CheckNameChange(CCSPlayerController player)
        {
            var steamId = player.SteamID;
            var currentName = player.PlayerName;

            if (!_lastKnownName.TryGetValue(steamId, out var previousName))
            {
                _lastKnownName[steamId] = currentName;
                return;
            }

            if (previousName == currentName) return;

            _lastKnownName[steamId] = currentName;

            if (!_changeTimestamps.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<double>(20);
                _changeTimestamps[steamId] = hist;
            }

            var now = Server.CurrentTime;
            hist.Add(now);

            var recentChanges = hist.Items.Count(t => now - t <= WindowSeconds);
            var limit = Math.Max(1, (int)(BaseMaxChangesPerWindow * _multiplier));

            if (recentChanges >= limit)
            {
                _onDetected(player, Name,
                    $"Слишком частая смена ника: {recentChanges} раз за {WindowSeconds / 60:F0} минут (текущий ник: {currentName})");
            }
        }
    }
}
