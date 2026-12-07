using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Utils;
using SAC.Config;

namespace SAC.Modules
{
    /// <summary>
    /// Детектирует Wallhack через трассировку лучей: если игрок регулярно смотрит точно
    /// в сторону противника, которого не может видеть (луч по направлению взгляда
    /// упирается в стену раньше, чем достигает противника), это подозрительно.
    ///
    /// Эта версия — под CounterStrikeSharp 1.0.373 (net10.0). Начиная примерно с v1.0.372
    /// (сразу после перехода CS# на .NET 10) в сам API добавлена нативная трассировка —
    /// CounterStrikeSharp.API.Modules.Utils.Trace. Сторонняя библиотека CS2TraceRay здесь
    /// больше не нужна и не подключена (в отличие от net8.0/1.0.305-версии этого файла).
    /// </summary>
    public class WallhackModule : IModule
    {
        public string Name => "Wallhack";

        private readonly SacConfig _config;
        private readonly Action<CCSPlayerController, string, string> _onDetected;

        // Отметки времени "подозрительных взглядов сквозь стену" за последние N секунд, по игроку.
        private readonly Dictionary<ulong, RollingHistory<double>> _suspiciousLooks = new();

        private float _multiplier = 1.0f;
        private int _tickCounter;

        public WallhackModule(SacConfig config, Action<CCSPlayerController, string, string> onDetected)
        {
            _config = config;
            _onDetected = onDetected;
        }

        public void SetSensitivityMultiplier(float multiplier) => _multiplier = multiplier;

        public void OnRoundStart()
        {
            _suspiciousLooks.Clear();
        }

        public void OnWeaponFire(CCSPlayerController player, EventWeaponFire @event)
        {
        }

        public void OnPlayerHurt(CCSPlayerController victim, CCSPlayerController attacker, EventPlayerHurt @event)
        {
        }

        /// <summary>
        /// Вызывается из SACPlugin каждый тик для всех живых, не ботов, игроков.
        /// Сама трассировка выполняется не каждый тик, а раз в N тиков (см. конфиг) —
        /// проверка направления взгляда против всех противников на каждом тике для
        /// каждого игрока была бы неоправданно дорогой (O(игроки²) трассировок в секунду).
        /// </summary>
        public void OnTick(CCSPlayerController player, CCSPlayerPawn pawn, List<CCSPlayerController> allPlayers)
        {
            if (player == null || !player.IsValid || player.IsBot) return;
            if (pawn == null || !pawn.IsValid || pawn.Health <= 0) return;

            _tickCounter++;
            var everyN = Math.Max(1, _config.WallhackCheckEveryNTicks);

            // Разносим проверки разных игроков по разным тикам внутри окна из N тиков
            // (используя SteamID вместо общего счётчика), чтобы нагрузка от трассировки
            // не приходилась на один и тот же тик для всех игроков сразу.
            if ((_tickCounter + (int)(player.SteamID % (ulong)everyN)) % everyN != 0) return;

            if (EyeAngleAccessor.TryGetEyeAngles(pawn) is not { } eyeAngles) return;

            var eyePosition = pawn.AbsOrigin;
            if (eyePosition == null) return;

            // Позиция глаз = AbsOrigin + вертикальное смещение ViewOffset.
            var eyePos = new Vector(eyePosition.X, eyePosition.Y, eyePosition.Z + pawn.ViewOffset.Z);

            foreach (var target in allPlayers)
            {
                if (target == null || !target.IsValid || target.IsBot) continue;
                if (target.SteamID == player.SteamID) continue;
                if (target.TeamNum == player.TeamNum) continue; // проверяем только противников

                var targetPawn = target.PlayerPawn?.Value;
                if (targetPawn == null || !targetPawn.IsValid || targetPawn.Health <= 0) continue;

                var targetOrigin = targetPawn.AbsOrigin;
                if (targetOrigin == null) continue;

                EvaluateLookTowardsTarget(player, pawn, eyeAngles, eyePos, target, targetPawn, targetOrigin);
            }
        }

        private void EvaluateLookTowardsTarget(
            CCSPlayerController player, CCSPlayerPawn pawn, QAngle eyeAngles, Vector eyePosition,
            CCSPlayerController target, CCSPlayerPawn targetPawn, Vector targetOrigin)
        {
            var toTarget = new Vector(targetOrigin.X - eyePosition.X, targetOrigin.Y - eyePosition.Y, targetOrigin.Z - eyePosition.Z);
            var distance = MathF.Sqrt(toTarget.X * toTarget.X + toTarget.Y * toTarget.Y + toTarget.Z * toTarget.Z);

            if (distance > _config.WallhackMaxDistanceUnits || distance < 1f) return;

            // Угол между направлением взгляда (из EyeAngles) и вектором на противника.
            var angleToTarget = AngleBetweenViewAndTarget(eyeAngles, toTarget, distance);
            var maxAngle = _config.WallhackMaxAngleDegrees * _multiplier;
            if (angleToTarget > maxAngle) return;

            // Игрок смотрит точно в сторону противника — теперь проверяем трассировкой,
            // действительно ли он его видит (Masks.Shot включает игроков), или обзор
            // блокирует стена/геометрия карты (трасса упёрлась в непроходимую поверхность
            // раньше, чем достигла позиции противника).
            var trace = Trace.TraceShape(eyePosition, eyeAngles, pawn, new TraceOptions
            {
                InteractsWith = Masks.Shot
            });

            if (!trace.DidHit()) return; // луч ушёл в бесконечность — открытое пространство, не WH

            var hitEntity = trace.HitEntity();
            var hitIsTarget = hitEntity.IsValid && hitEntity.Index == targetPawn.Index;

            if (hitIsTarget)
            {
                // Противник реально виден по прямой — это нормальное прицеливание, не WH.
                return;
            }

            // Луч упёрся не в противника (в геометрию карты/стену), при этом игрок
            // смотрит точно в его сторону на разумной дистанции — подозрительный взгляд.
            RegisterSuspiciousLook(player, target, angleToTarget, distance);
        }

        /// <summary>
        /// Угол (градусов) между направлением взгляда и вектором на цель.
        /// </summary>
        private static float AngleBetweenViewAndTarget(QAngle eyeAngles, Vector toTarget, float distance)
        {
            var yawToTarget = MathF.Atan2(toTarget.Y, toTarget.X) * (180f / MathF.PI);
            var pitchToTarget = MathF.Asin(Math.Clamp(toTarget.Z / distance, -1f, 1f)) * (180f / MathF.PI);

            var yawDelta = AngleMath.DeltaDegrees(eyeAngles.Y, yawToTarget);
            // Pitch в игре обычно хранится в диапазоне, где "вниз" положительный — знак не важен
            // для расчёта модуля отклонения, поэтому просто берём разницу по модулю.
            var pitchDelta = AngleMath.DeltaDegrees(-eyeAngles.X, pitchToTarget);

            return MathF.Sqrt(yawDelta * yawDelta + pitchDelta * pitchDelta);
        }

        private void RegisterSuspiciousLook(CCSPlayerController player, CCSPlayerController target, float angle, float distance)
        {
            var steamId = player.SteamID;
            var windowSize = Math.Max(1, _config.WallhackSuspiciousThreshold * 3); // запас в истории на всякий случай

            if (!_suspiciousLooks.TryGetValue(steamId, out var hist))
            {
                hist = new RollingHistory<double>(windowSize);
                _suspiciousLooks[steamId] = hist;
            }

            var now = Server.CurrentTime;
            hist.Add(now);

            var windowSeconds = _config.WallhackWindowSeconds;
            var recentCount = hist.Items.Count(t => now - t <= windowSeconds);

            var threshold = Math.Max(1, _config.WallhackSuspiciousThreshold);

            if (recentCount < threshold)
            {
                // Не баним с первого подозрительного взгляда — только по накопленному
                // устойчивому паттерну (10+ раз за 5 секунд по умолчанию).
                return;
            }

            _onDetected(player, Name,
                $"Устойчивый паттерн взглядов сквозь стену на противника {target.PlayerName}: " +
                $"{recentCount} раз за {windowSeconds:F0} с (угол {angle:F1}°, дистанция {distance:F0} u)");

            hist.Clear();
        }
    }
}
