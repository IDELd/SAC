using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace SAC.Modules
{
    /// <summary>
    /// Снимок положения прицела игрока в конкретный момент времени.
    /// Используется модулями AimbotModule, AimlockModule, AntiAimModule и др.
    /// для анализа истории движения прицела.
    /// </summary>
    public readonly struct AngleSnapshot
    {
        public readonly double Timestamp;
        public readonly QAngle Angle;

        public AngleSnapshot(double timestamp, QAngle angle)
        {
            Timestamp = timestamp;
            Angle = angle;
        }
    }

    /// <summary>
    /// Снимок скорости и положения игрока для анализа движения (bhop, autostrafe, nulls).
    /// </summary>
    public readonly struct MovementSnapshot
    {
        public readonly double Timestamp;
        public readonly Vector Velocity;
        public readonly bool OnGround;
        public readonly bool JumpPressed;

        public MovementSnapshot(double timestamp, Vector velocity, bool onGround, bool jumpPressed)
        {
            Timestamp = timestamp;
            Velocity = velocity;
            OnGround = onGround;
            JumpPressed = jumpPressed;
        }
    }

    /// <summary>
    /// Скользящая история фиксированного размера для хранения снимков по каждому игроку.
    /// </summary>
    public class RollingHistory<T>
    {
        private readonly List<T> _items = new();
        private readonly int _capacity;

        public RollingHistory(int capacity)
        {
            _capacity = capacity;
        }

        public IReadOnlyList<T> Items => _items;

        public void Add(T item)
        {
            _items.Add(item);
            if (_items.Count > _capacity)
            {
                _items.RemoveAt(0);
            }
        }

        public void Clear() => _items.Clear();
    }

    /// <summary>
    /// Вспомогательные математические функции для расчёта углов обзора.
    /// </summary>
    public static class AngleMath
    {
        /// <summary>
        /// Считает кратчайшую угловую разницу между двумя углами в градусах (с учётом перехода через 180/-180).
        /// </summary>
        public static float DeltaDegrees(float a, float b)
        {
            float diff = (a - b) % 360f;
            if (diff > 180f) diff -= 360f;
            if (diff < -180f) diff += 360f;
            return Math.Abs(diff);
        }

        /// <summary>
        /// Суммарная угловая скорость (yaw + pitch) между двумя снимками, градусов в секунду.
        /// </summary>
        public static float AngularVelocity(AngleSnapshot from, AngleSnapshot to)
        {
            double dt = to.Timestamp - from.Timestamp;
            if (dt <= 0.0001) return 0f;

            float dYaw = DeltaDegrees(to.Angle.Y, from.Angle.Y);
            float dPitch = DeltaDegrees(to.Angle.X, from.Angle.X);
            float dist = MathF.Sqrt(dYaw * dYaw + dPitch * dPitch);

            return (float)(dist / dt);
        }
    }

    /// <summary>
    /// Устойчивый к версиям CounterStrikeSharp способ получить угол обзора игрока (EyeAngles).
    ///
    /// Проблема: в разных версиях CS# свойство EyeAngles объявлено в разных классах иерархии
    /// (в 1.0.305 — на базовом CCSPlayerPawnBase; начиная примерно с 1.0.370+ — конкретно
    /// на CCSPlayerPawn). Если плагин СКОМПИЛИРОВАН против одной версии nuget-пакета,
    /// в IL зашивается прямой вызов конкретного метода конкретного класса
    /// (например, CCSPlayerPawnBase.get_EyeAngles()). Если на сервере в рантайме загружена
    /// ДРУГАЯ версия CounterStrikeSharp.dll, где этого метода на этом классе уже нет —
    /// получаем System.MissingMethodException, даже если сборка прошла без единой ошибки
    /// (несовпадение build-time и runtime версий CS#, а не баг в вашем коде как таковой).
    ///
    /// Решение: искать свойство "EyeAngles" через reflection по фактически загруженному типу
    /// CCSPlayerPawn в рантайме, а не жёстко вызывать конкретный класс из IL. Reflection находит
    /// свойство там, где оно РЕАЛЬНО объявлено в загруженной сборке, независимо от того, как это
    /// было на момент компиляции. Если и это не сработает — два резервных пути через схемные
    /// поля v_angle и AbsRotation, которые не переезжали между классами ни в одной известной версии.
    /// </summary>
    public static class EyeAngleAccessor
    {
        // PropertyInfo ищется один раз и кэшируется — reflection недёшев, а этот метод
        // вызывается потенциально каждый тик для каждого игрока.
        private static readonly System.Reflection.PropertyInfo? EyeAnglesProperty =
            typeof(CCSPlayerPawn).GetProperty("EyeAngles",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        /// <summary>
        /// Возвращает угол обзора игрока или null, если получить его не удалось
        /// (пешка невалидна или ни один из известных путей получения угла не сработал).
        /// Никогда не бросает исключение наружу — все ошибки перехватываются внутри.
        /// </summary>
        public static QAngle? TryGetEyeAngles(CCSPlayerPawn? pawn)
        {
            if (pawn == null || !pawn.IsValid) return null;

            // 1) Основной путь — reflection по имени свойства. Устойчив к тому, что EyeAngles
            //    "переехал" между CCSPlayerPawnBase и CCSPlayerPawn в разных версиях CS#.
            try
            {
                if (EyeAnglesProperty != null)
                {
                    var value = EyeAnglesProperty.GetValue(pawn);
                    if (value is QAngle qAngle) return qAngle;
                }
            }
            catch
            {
                // Переходим к следующему варианту — сюда попадаем, если даже reflection
                // столкнулась с несовместимостью (например, из-за более глубокой смены API).
            }

            // 2) v_angle (CBasePlayerPawn.V_angle, схемное поле "v_angle") — это поле не
            //    переезжало между классами ни в 1.0.305, ни в 1.0.374, самый стабильный вариант.
            try
            {
                return pawn.V_angle;
            }
            catch
            {
                // Переходим к последнему варианту.
            }

            // 3) AbsRotation — угол корневого узла модели (CBodyComponent.SceneNode.AbsRotation).
            //    Менее точен для стрельбы (это угол модели, а не строго угол камеры), но почти
            //    всегда доступен как последний резерв, чтобы детекторы не отключались полностью.
            try
            {
                return pawn.AbsRotation;
            }
            catch
            {
                return null;
            }
        }
    }
}
