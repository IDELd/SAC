using Newtonsoft.Json;

namespace SAC.Config
{
    /// <summary>
    /// Конфигурация плагина SAC, загружаемая из Config/sac_config.json.
    /// </summary>
    public class SacConfig
    {
        [JsonProperty("salt")]
        public string Salt { get; set; } = "CHANGE_ME_TO_RANDOM_32_CHARS";

        [JsonProperty("http_port")]
        public int HttpPort { get; set; } = 27016;

        [JsonProperty("reports_for_masscheck")]
        public int ReportsForMassCheck { get; set; } = 3;

        [JsonProperty("report_window_seconds")]
        public int ReportWindowSeconds { get; set; } = 600;

        [JsonProperty("aimbot_max_angular_velocity")]
        public float AimbotMaxAngularVelocity { get; set; } = 1200f;

        [JsonProperty("aimbot_preshot_window")]
        public float AimbotPreshotWindow { get; set; } = 0.2f;

        [JsonProperty("bhop_timing_tolerance")]
        public float BhopTimingTolerance { get; set; } = 0.02f;

        [JsonProperty("inhuman_accuracy_threshold")]
        public float InhumanAccuracyThreshold { get; set; } = 0.8f;

        [JsonProperty("competitive_game_modes")]
        public int[] CompetitiveGameModes { get; set; } = new[] { 1, 2 };

        [JsonProperty("warning_attempts_before_ban")]
        public int WarningAttemptsBeforeBan { get; set; } = 4;

        [JsonProperty("warning_reset_after_clean_rounds")]
        public int WarningResetAfterCleanRounds { get; set; } = 10;

        [JsonProperty("ban_duration_hours")]
        public int BanDurationHours { get; set; } = 168;

        [JsonProperty("demo_recording_enabled")]
        public bool DemoRecordingEnabled { get; set; } = true;

        [JsonProperty("demo_folder")]
        public string DemoFolder { get; set; } = "dataset/demos";

        [JsonProperty("consent_required")]
        public bool ConsentRequired { get; set; } = true;

        [JsonProperty("consent_kick_delay_seconds")]
        public int ConsentKickDelaySeconds { get; set; } = 5;

        [JsonProperty("tip_message_enabled")]
        public bool TipMessageEnabled { get; set; } = true;

        /// <summary>
        /// N-подтверждение: сколько раз подряд за один раунд должен сработать детектор
        /// (DoubleTap, Bhop и т.п.), прежде чем это вообще передаётся дальше в систему
        /// предупреждений/бана. Это отдельный, более ранний фильтр шума, чем
        /// WarningAttemptsBeforeBan — он не даёт даже одному ложному срабатыванию (лагу,
        /// боту, сетевому артефакту) дойти до счётчика предупреждений игрока.
        /// </summary>
        [JsonProperty("detection_strikes_required")]
        public int DetectionStrikesRequired { get; set; } = 3;

        /// <summary>
        /// Минимальный интервал между выстрелами по оружию (мс), ниже которого срабатывание
        /// DoubleTap считается подозрительным. Ключ — classname оружия (weapon_ak47 и т.д.).
        /// Для оружия, которого нет в таблице, используется <see cref="DoubleTapDefaultThresholdMs"/>.
        /// ВНИМАНИЕ: значения для weapon_p90, weapon_negev, weapon_m249, weapon_ak47, weapon_m4a1,
        /// weapon_m4a1_silencer, weapon_awp заданы явно по запросу и уже включают запас 10-15%
        /// ниже паспортного минимального интервала. Остальные веса — по данным открытых источников
        /// о RPM CS2 (на момент правки, сентябрь 2026), тоже с запасом ~15%; ПЕРЕД боевым использованием
        /// рекомендуется сверить их с реальными логами вашего сервера (см. раздел "Что проверить" в ответе).
        /// </summary>
        [JsonProperty("weapon_doubletap_threshold_ms")]
        public Dictionary<string, int> WeaponDoubleTapThresholdMs { get; set; } = new()
        {
            // --- Значения, заданные явно (проверенные) ---
            { "weapon_ak47", 85 },
            { "weapon_m4a1", 76 },
            { "weapon_m4a1_silencer", 76 },
            { "weapon_awp", 1241 },
            { "weapon_p90", 55 },
            { "weapon_negev", 50 },
            { "weapon_m249", 65 },

            // --- Остальные автоматические веса — оценка по открытым RPM-данным CS2, требует проверки ---
            { "weapon_aug", 85 },
            { "weapon_sg556", 94 },
            { "weapon_famas", 76 },
            { "weapon_galilar", 76 },
            { "weapon_mac10", 64 },
            { "weapon_mp9", 60 },
            { "weapon_mp7", 68 },
            { "weapon_mp5sd", 68 },
            { "weapon_ump45", 76 },
            { "weapon_bizon", 68 },

            // --- Болтовые/полуавтоматические снайперки: интервал большой, порог намеренно щадящий,
            //     чтобы ловить только явные аномалии вроде 0 мс из лога (боты) ---
            { "weapon_ssg08", 700 },
            { "weapon_scar20", 180 },
            { "weapon_g3sg1", 180 },
        };

        /// <summary>
        /// Порог по умолчанию (мс) для любого оружия, отсутствующего в таблице выше
        /// (например, пистолеты, не перечисленные явно). Специально консервативный
        /// (маленький), чтобы не банить за то, для чего нет проверенных данных.
        /// </summary>
        [JsonProperty("weapon_doubletap_default_threshold_ms")]
        public int DoubleTapDefaultThresholdMs { get; set; } = 40;

        /// <summary>
        /// Окно времени (секунд) для накопления статистики Wallhack-модуля.
        /// </summary>
        [JsonProperty("wallhack_window_seconds")]
        public float WallhackWindowSeconds { get; set; } = 5f;

        /// <summary>
        /// Сколько "подозрительных взглядов сквозь стену" за окно WallhackWindowSeconds
        /// считается устойчивым паттерном Wallhack.
        /// </summary>
        [JsonProperty("wallhack_suspicious_threshold")]
        public int WallhackSuspiciousThreshold { get; set; } = 10;

        /// <summary>
        /// Максимальный угол (градусов) между направлением взгляда и вектором на противника,
        /// при котором взгляд считается "точным прицеливанием" сквозь стену.
        /// </summary>
        [JsonProperty("wallhack_max_angle_degrees")]
        public float WallhackMaxAngleDegrees { get; set; } = 5f;

        /// <summary>
        /// Максимальная дистанция (юниты) до противника, дальше которой взгляд не учитывается
        /// (слишком далеко, чтобы WH-читер осмысленно прицеливался).
        /// </summary>
        [JsonProperty("wallhack_max_distance_units")]
        public float WallhackMaxDistanceUnits { get; set; } = 2000f;

        /// <summary>
        /// Трассировка луча — операция не бесплатная, поэтому Wallhack-модуль проверяет
        /// каждого живого игрока не каждый тик, а раз в N тиков (по умолчанию раз в 8 тиков
        /// при 64 tick/s ≈ 8 проверок в секунду на пару игроков).
        /// </summary>
        [JsonProperty("wallhack_check_every_n_ticks")]
        public int WallhackCheckEveryNTicks { get; set; } = 8;

        /// <summary>
        /// Загружает конфигурацию из файла. Если файл отсутствует — создаёт со значениями по умолчанию.
        /// </summary>
        public static SacConfig Load(string path)
        {
            if (!File.Exists(path))
            {
                var def = new SacConfig();
                File.WriteAllText(path, JsonConvert.SerializeObject(def, Formatting.Indented));
                return def;
            }

            var json = File.ReadAllText(path);
            return JsonConvert.DeserializeObject<SacConfig>(json) ?? new SacConfig();
        }
    }
}
