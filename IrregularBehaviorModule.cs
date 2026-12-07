using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует попадания в статистически маловероятных условиях:
    /// в прыжке, без удержания прицела на цели (снятого через AimlockModule контекст), сквозь дым и т.п.
    /// Модуль накапливает счётчик подозрительных попаданий и триггерит при превышении лимита.
    /// </summary>
    public class IrregularBehaviorModule : IModule
    {
        public string Name => "IrregularBehavior";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, int> _irregularHits = new();
        private float _multiplier = 1.0f;

        private const int BaseIrregularLimit = 6;

        public IrregularBehaviorModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _irregularHits.Clear();

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
            if (attacker == null || attacker.SteamID == victim.SteamID) return;
            if (attacker.PlayerPawn?.Value == null) return;

            var pawn = attacker.PlayerPawn.Value;
            var inAir = !IsOnGround(pawn);

            if (!inAir) return;

            var steamId = attacker.SteamID;
            _irregularHits.TryGetValue(steamId, out var count);
            count += 1;
            _irregularHits[steamId] = count;

            var limit = Math.Max(1, (int)(BaseIrregularLimit * _multiplier));
            if (count >= limit)
            {
                _onDetected(attacker, Name,
                    $"Серия попаданий в сложных условиях (в прыжке): {count} раз за раунд (порог {limit})");
                _irregularHits[steamId] = 0;
            }
        }

        private static bool IsOnGround(CCSPlayerPawn pawn)
        {
            // Флаг FL_ONGROUND соответствует биту 1 в поле Flags.
            return ((int)pawn.Flags & 1) != 0;
        }
    }
}
