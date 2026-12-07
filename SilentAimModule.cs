using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Utils;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует "silent aim" — расхождение между направлением прицела игрока
    /// в момент выстрела и фактическим направлением попадания пули.
    /// </summary>
    public class SilentAimModule : IModule
    {
        public string Name => "SilentAim";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, QAngle> _lastFireAngle = new();
        private float _multiplier = 1.0f;

        private const float MaxDeviationDegrees = 8.0f;

        public SilentAimModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _lastFireAngle.Clear();

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
            if (player.PlayerPawn?.Value == null) return;
            _lastFireAngle[player.SteamID] = player.PlayerPawn.Value.EyeAngles;
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
            if (!_lastFireAngle.TryGetValue(attacker.SteamID, out var fireAngle)) return;
            if (attacker.PlayerPawn?.Value == null || victim.PlayerPawn?.Value == null) return;

            var shooterOrigin = attacker.PlayerPawn.Value.AbsOrigin;
            var victimOrigin = victim.PlayerPawn.Value.AbsOrigin;
            if (shooterOrigin == null || victimOrigin == null) return;

            var expectedYaw = CalculateYawToTarget(shooterOrigin, victimOrigin);
            var deviation = AngleMath.DeltaDegrees(fireAngle.Y, expectedYaw);
            var threshold = MaxDeviationDegrees * _multiplier;

            if (deviation >= threshold)
            {
                _onDetected(attacker, Name,
                    $"Направление прицела в момент выстрела не совпадает с точкой попадания: расхождение {deviation:F1}° (порог {threshold:F1}°)");
            }
        }

        private static float CalculateYawToTarget(Vector from, Vector to)
        {
            var dx = to.X - from.X;
            var dy = to.Y - from.Y;
            return (float)(Math.Atan2(dy, dx) * (180.0 / Math.PI));
        }
    }
}
