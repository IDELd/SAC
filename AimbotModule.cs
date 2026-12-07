using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Utils;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует резкие рывки прицела ("снап-аим"), сравнивая угол обзора
    /// незадолго до выстрела с углом обзора в момент выстрела.
    /// </summary>
    public class AimbotModule : IModule
    {
        public string Name => "Aimbot";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;
        private readonly Dictionary<ulong, RollingHistory<AngleSnapshot>> _history = new();
        private float _multiplier = 1.0f;

        private const int HistoryCapacity = 32;

        public AimbotModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart() => _history.Clear();

        /// <summary>
        /// Должен вызываться каждый серверный тик из SACPlugin для накопления истории углов.
        /// </summary>
        public void RecordAngle(CCSPlayerController player)
        {
            // Боты стреляют по серверной AI-логике без человеческой задержки/рывков прицела —
            // прогонять их через детектор аимбота бессмысленно и даёт только шум/ложные баны.
            if (player == null || !player.IsValid || player.IsBot) return;

            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.Health <= 0) return;

            // EyeAngles читается через устойчивый к версиям CS# помощник (см. DetectionCommon.cs) —
            // прямой pawn.EyeAngles может упасть с MissingMethodException при рассинхроне
            // build-time/runtime версий CounterStrikeSharp. Паттерн "is not { } angle" корректно
            // работает независимо от того, является ли QAngle структурой (Nullable<QAngle>)
            // или классом (nullable-аннотация) в конкретной версии API — в обоих случаях после
            // успешного сопоставления angle имеет тип QAngle без обёртки.
            if (EyeAngleAccessor.TryGetEyeAngles(pawn) is not { } angle) return;

            var steamId = player.SteamID;
            var now = Server.CurrentTime;

            if (!_history.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<AngleSnapshot>(HistoryCapacity);
                _history[steamId] = hist;
            }

            hist.Add(new AngleSnapshot(now, angle));
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
            if (player == null || !player.IsValid || player.IsBot) return;

            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.Health <= 0) return;

            if (!_history.TryGetValue(player.SteamID, out var hist) || hist.Items.Count < 2) return;

            var now = Server.CurrentTime;
            var preShotWindow = _config.AimbotPreshotWindow;

            // Ищем снимок, максимально близкий к началу окна "до выстрела"
            AngleSnapshot? beforeShot = null;
            foreach (var snap in hist.Items)
            {
                if (now - snap.Timestamp >= preShotWindow)
                {
                    beforeShot = snap;
                }
            }

            if (beforeShot == null) return;

            var lastSnap = hist.Items[^1];
            var angularVelocity = AngleMath.AngularVelocity(beforeShot.Value, lastSnap);
            var threshold = _config.AimbotMaxAngularVelocity * _multiplier;

            if (angularVelocity >= threshold)
            {
                _onDetected(player, Name,
                    $"Резкий рывок прицела перед выстрелом: {angularVelocity:F0}°/с (порог {threshold:F0}°/с)");
            }
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
            // Основная логика Aimbot строится вокруг выстрела, урон здесь дополнительно не анализируется.
        }
    }
}
