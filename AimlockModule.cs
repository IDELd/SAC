using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "аимлок" — аномально точное удержание прицела на движущейся цели
    /// на протяжении длительного времени.
    /// </summary>
    public class AimlockModule : IModule
    {
        public string Name => "Aimlock";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;

        // Для каждого атакующего храним, сколько секунд подряд его прицел
        // удерживает крайне малое отклонение от цели, и время начала слежения.
        private readonly Dictionary<ulong, (ulong targetSteamId, double lockStartedAt, float minDeltaSum, int samples)> _tracking = new();

        private float _multiplier = 1.0f;
        private const float MaxDeltaDegrees = 1.5f; // максимальное отклонение прицела от цели, считающееся "точным слежением"
        private const double RequiredLockSeconds = 1.0;

        public AimlockModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _tracking.Clear();

        /// <summary>
        /// Вызывается каждый тик из SACPlugin: проверяет, насколько точно прицел атакующего
        /// следует за ближайшей вражеской целью.
        /// </summary>
        public void EvaluateTracking(CCSPlayerController attacker, CCSPlayerController target, float angleDeltaToTarget)
        {
            var threshold = MaxDeltaDegrees * _multiplier;
            var now = Server.CurrentTime;
            var steamId = attacker.SteamID;

            if (angleDeltaToTarget > threshold)
            {
                _tracking.Remove(steamId);
                return;
            }

            if (!_tracking.TryGetValue(steamId, out var state) || state.targetSteamId != target.SteamID)
            {
                _tracking[steamId] = (target.SteamID, now, angleDeltaToTarget, 1);
                return;
            }

            state.minDeltaSum += angleDeltaToTarget;
            state.samples += 1;
            _tracking[steamId] = state;

            var lockedDuration = now - state.lockStartedAt;
            if (lockedDuration >= RequiredLockSeconds)
            {
                var avgDelta = state.minDeltaSum / state.samples;
                _onDetected(attacker, Name,
                    $"Аномально точное сопровождение цели {lockedDuration:F1} с подряд (ср. отклонение {avgDelta:F2}°)");
                _tracking.Remove(steamId);
            }
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }
    }
}
