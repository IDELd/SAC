using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Commands;
using SAC.Config;
using SAC.Modules;
using SAC.Services;

namespace SAC
{
    /// <summary>
    /// Главный класс плагина SAC (Super Anti Cheat) — серверного алгоритмического
    /// античита для CS2 на базе CounterStrikeSharp.
    /// </summary>
    public class SACPlugin : BasePlugin
    {
        public override string ModuleName => "SAC - Super Anti Cheat";
        public override string ModuleVersion => "1.0.0";
        public override string ModuleAuthor => "SAC Team";
        public override string ModuleDescription => "Server-side anti-cheat for CS2 with algorithmic detection modules.";

        private const string MatchIdAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public string CurrentMatchId { get; private set; } = string.Empty;

        public ChatService ChatService { get; private set; } = null!;
        public DataCollector DataCollector { get; private set; } = null!;
        public SACnetRegistry SACnetRegistry { get; private set; } = null!;
        public ReportService ReportService { get; private set; } = null!;
        public MassCheckService MassCheckService { get; private set; } = null!;
        public BanService BanService { get; private set; } = null!;
        public WarningService WarningService { get; private set; } = null!;
        public WarningCounterService WarningCounterService { get; private set; } = null!;
        public SchizophreniaService SchizophreniaService { get; private set; } = null!;
        public SacKillService SacKillService { get; private set; } = null!;
        public ConsentService ConsentService { get; private set; } = null!;
        public List<IModule> Modules { get; private set; } = new();

        private SacConfig _config = null!;
        private readonly Random _random = new();
        private bool _demoRecordingActive;

        // Типизированные ссылки на модули, которым нужны дополнительные per-tick методы
        // сверх интерфейса IModule (сам список Modules хранится как List<IModule>, поэтому
        // кэшируем сюда типизированные ссылки один раз при загрузке, а не через
        // Modules.OfType<T>() на каждом тике).
        private AimbotModule? _aimbotModule;
        private BhopModule? _bhopModule;
        private WallhackModule? _wallhackModule;

        public override void Load(bool hotReload)
        {
            var configPath = Path.Combine(ModuleDirectory, "Config", "sac_config.json");
            _config = SacConfig.Load(configPath);

            ChatService = new ChatService();
            DataCollector = new DataCollector(ModuleDirectory, _config.Salt);
            SACnetRegistry = new SACnetRegistry(ModuleDirectory, ChatService);
            BanService = new BanService(ModuleDirectory, _config, ChatService, DataCollector, SACnetRegistry);
            WarningService = new WarningService();
            WarningCounterService = new WarningCounterService(ModuleDirectory, _config, BanService, DataCollector);
            SchizophreniaService = new SchizophreniaService(this);
            SacKillService = new SacKillService(this);
            ConsentService = new ConsentService(this, _config);

            InitializeModules();

            _aimbotModule = Modules.OfType<AimbotModule>().FirstOrDefault();
            _bhopModule = Modules.OfType<BhopModule>().FirstOrDefault();
            _wallhackModule = Modules.OfType<WallhackModule>().FirstOrDefault();

            MassCheckService = new MassCheckService(this, ChatService, Modules);
            ReportService = new ReportService(_config, ChatService, MassCheckService);

            RegisterListeners();

            if (_config.DemoRecordingEnabled)
            {
                Server.ExecuteCommand("tv_enable 1");
                Server.ExecuteCommand("tv_autorecord 1");
            }

            if (hotReload)
            {
                CurrentMatchId = GenerateMatchId();
            }
        }

        public override void Unload(bool hotReload)
        {
            if (_demoRecordingActive)
            {
                Server.ExecuteCommand("tv_stoprecord");
            }
        }

        /// <summary>
        /// Обрабатывает обнаружение чита любым модулем: сначала показывает эффекты режима
        /// шизофрении и показательное устранение ботом SAC, затем передаёт управление
        /// в систему прогрессивных предупреждений (4 попытки перед окончательным баном).
        /// </summary>
        private void OnCheatDetected(CCSPlayerController player, string moduleName, string reason)
        {
            if (player?.IsValid != true) return;

            // Забаненные игроки не участвуют в детекции повторно — они уже отбывают бан.
            if (BanService.IsBanned(player.SteamID)) return;

            Server.PrintToConsole($"[SAC] Модуль {moduleName} обнаружил нарушение у {player.PlayerName}: {reason}");

            var attempt = WarningCounterService.RegisterDetection(player, moduleName, reason);

            // Показательный эффект — только для по-настоящему активных читеров, ещё не забаненных.
            if (attempt < _config.WarningAttemptsBeforeBan)
            {
                SchizophreniaService.Start(player);
            }
        }

        private void InitializeModules()
        {
            Action<CCSPlayerController, string, string> onDetected = OnCheatDetected;

            Modules = new List<IModule>
            {
                new AimbotModule(_config, onDetected),
                new AimlockModule(_config, onDetected),
                new SilentAimModule(_config, onDetected),
                new InhumanAccuracyModule(_config, onDetected),
                new IrregularBehaviorModule(_config, onDetected),
                new AutoStrafeModule(_config, onDetected),
                new BhopModule(_config, onDetected),
                new HyperscrollModule(_config, onDetected),
                new NullsModule(_config, onDetected),
                new AntiAimModule(_config, onDetected),
                new DllInjectionModule(_config, onDetected),
                new DeSubtickingModule(_config, onDetected),
                new DoubleTapModule(_config, onDetected),
                new InvalidCvarModule(_config, onDetected),
                new InvalidInputModule(_config, onDetected),
                new NameChangerModule(_config, onDetected),
                new SubtickSpamModule(_config, onDetected),
                new WallhackModule(_config, onDetected),
            };
        }

        private void RegisterListeners()
        {
            RegisterEventHandler<EventPlayerConnectFull>(OnPlayerConnectFull);
            RegisterEventHandler<EventPlayerDisconnect>(OnPlayerDisconnect);
            RegisterEventHandler<EventRoundStart>(OnRoundStart);
            RegisterEventHandler<EventRoundEnd>(OnRoundEnd);
            RegisterEventHandler<EventWeaponFire>(OnWeaponFire);
            RegisterEventHandler<EventPlayerHurt>(OnPlayerHurt);
            RegisterEventHandler<EventPlayerDeath>(OnPlayerDeath);
            RegisterEventHandler<EventPlayerSpawn>(OnPlayerSpawn);

            // Per-tick подписка — единственный способ дать модулям вроде BhopModule
            // (переход FL_ONGROUND), AimbotModule (история углов) и WallhackModule
            // (трассировка лучей) реально получать данные каждый тик. Listeners.OnTick —
            // стабильный, давно существующий API CS#, не завязанный на конкретную версию.
            RegisterListener<Listeners.OnTick>(OnGameTick);
        }

        /// <summary>
        /// Вызывается каждый серверный тик. Прогоняет по всем живым, не ботам, игрокам
        /// per-tick методы модулей, которые не привязаны к конкретному игровому событию
        /// (в отличие от OnWeaponFire/OnPlayerHurt, у которых уже есть свои события CS#).
        ///
        /// ВНИМАНИЕ (см. также итоговый ответ, раздел "Предупреждаю о местах..."): та же
        /// проблема "метод определён, но никогда не вызывается", что была у BhopModule,
        /// актуальна ещё для нескольких модулей — AutoStrafeModule.RecordAirMovement,
        /// AntiAimModule.RecordIdleAngle, NullsModule.OnMoveInput, HyperscrollModule.OnJumpButtonPressed.
        /// Сюда, в OnGameTick, добавлены вызовы только для модулей из этого тикета
        /// (Aimbot, Bhop, Wallhack) — остальные по-прежнему мертвы и не детектируют,
        /// сохраняя текущее (нерабочее) поведение, чтобы не расширять объём правки.
        /// </summary>
        private void OnGameTick()
        {
            List<CCSPlayerController>? players = null;

            foreach (var player in Utilities.GetPlayers())
            {
                if (player == null || !player.IsValid || player.IsBot) continue;

                var pawn = player.PlayerPawn?.Value;
                if (pawn == null || !pawn.IsValid || pawn.Health <= 0) continue;

                _aimbotModule?.RecordAngle(player);
                _bhopModule?.OnTick(player, pawn);

                if (_wallhackModule != null)
                {
                    // Список игроков нужен только Wallhack-модулю (для перебора противников),
                    // поэтому строим его лениво и один раз на тик, а не на каждого игрока.
                    players ??= Utilities.GetPlayers().Where(p => p is { IsValid: true, IsBot: false }).ToList();
                    _wallhackModule.OnTick(player, pawn, players);
                }
            }
        }

        [ConsoleCommand("sac_report", "Открыть меню жалобы на игрока")]
        [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
        public void OnSacReportCommand(CCSPlayerController? player, CommandInfo commandInfo)
        {
            if (player == null) return;
            ReportService.OpenReportMenu(player);
        }

        [ConsoleCommand("sac_status", "Показать статус SAC и текущий ID матча")]
        [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
        public void OnSacStatusCommand(CCSPlayerController? player, CommandInfo commandInfo)
        {
            if (player == null) return;
            player.PrintToChat($"[SAC] Античит активен. Загружено модулей: {Modules.Count}. ID матча: {CurrentMatchId}");
        }

        [ConsoleCommand("sac_appeal", "Открыть меню апелляции")]
        [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
        public void OnSacAppealCommand(CCSPlayerController? player, CommandInfo commandInfo)
        {
            if (player == null) return;
            BanService.OpenAppealMenu(player);
        }

        private HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo info)
        {
            var player = @event.Userid;
            if (player?.IsValid != true || player.IsBot) return HookResult.Continue;

            WarningService.ShowWarningIfNeeded(player);

            if (BanService.IsBanned(player.SteamID))
            {
                player.PrintToCenterHtml(
                    "<font color='red' size='22'>Ваш аккаунт находится в SAC блокировке на этом сервере!</font><br/>" +
                    "<font color='white' size='16'>В начале раунда, вы будете автоматически убиты!</font>");
            }

            // Запрос согласия на сбор данных ПЕРЕНЕСЁН отсюда в OnPlayerSpawn (см. ConsentService —
            // там подробно расписано, почему открытие HTML-меню прямо в OnPlayerConnectFull
            // падает с NullReferenceException в CenterHtmlMenuInstance.RemoveOnTickListener).

            return HookResult.Continue;
        }

        private HookResult OnPlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo info)
        {
            var player = @event.Userid;
            if (player?.IsValid == true)
            {
                ConsentService.ClearOnDisconnect(player.SteamID);
            }

            var connectedCount = Utilities.GetPlayers().Count(p => p is { IsValid: true, IsBot: false });
            WarningService.ResetIfServerEmpty(connectedCount - 1);
            return HookResult.Continue;
        }

        private HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
        {
            if (string.IsNullOrEmpty(CurrentMatchId))
            {
                CurrentMatchId = GenerateMatchId();

                var players = Utilities.GetPlayers().Where(p => p is { IsValid: true, IsBot: false }).ToList();

                string? demoFile = null;
                if (_config.DemoRecordingEnabled)
                {
                    var demoName = $"{CurrentMatchId}_{DateTime.UtcNow:yyyy-MM-dd_HHmmss}";
                    demoFile = $"{_config.DemoFolder}/{demoName}.dem";
                    Server.ExecuteCommand($"tv_record {_config.DemoFolder}/{demoName}");
                    _demoRecordingActive = true;
                }

                DataCollector.SaveMatchMeta(CurrentMatchId, Server.MapName, players, demoFile);
            }

            foreach (var module in Modules)
            {
                module.OnRoundStart();
            }

            WarningCounterService.OnRoundStart();

            ChatService.PrintCheckStart();
            ChatService.PrintMatchId(CurrentMatchId);

            if (_config.TipMessageEnabled)
            {
                ChatService.PrintTip();
            }

            return HookResult.Continue;
        }

        private HookResult OnRoundEnd(EventRoundEnd @event, GameEventInfo info)
        {
            return HookResult.Continue;
        }

        private HookResult OnWeaponFire(EventWeaponFire @event, GameEventInfo info)
        {
            var player = @event.Userid;
            if (player?.IsValid != true) return HookResult.Continue;

            foreach (var module in Modules)
            {
                module.OnWeaponFire(player, @event);
            }

            return HookResult.Continue;
        }

        private HookResult OnPlayerHurt(EventPlayerHurt @event, GameEventInfo info)
        {
            var victim = @event.Userid;
            var attacker = @event.Attacker;

            if (victim?.IsValid != true || attacker?.IsValid != true) return HookResult.Continue;

            foreach (var module in Modules)
            {
                module.OnPlayerHurt(victim, attacker, @event);
            }

            return HookResult.Continue;
        }

        private HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
        {
            return HookResult.Continue;
        }

        private HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo info)
        {
            var player = @event.Userid;
            if (player?.IsValid != true || player.IsBot) return HookResult.Continue;

            // Забаненный игрок может выбрать команду, но в начале каждого раунда его убивают.
            if (BanService.IsBanned(player.SteamID))
            {
                var pawn = player.PlayerPawn?.Value;
                if (pawn != null && pawn.IsValid)
                {
                    pawn.CommitSuicide(false, true);
                }
                else
                {
                    Server.ExecuteCommand($"slay {player.UserId}");
                }
                return HookResult.Continue;
            }

            // Запрашиваем согласие на сбор данных здесь, а не в OnPlayerConnectFull (см. подробный
            // комментарий в ConsentService.RequestConsent). Метод сам идемпотентен — если игроку
            // уже показывали окно в этой сессии подключения (или он уже ответил), повторный вызов
            // на каждом следующем спавне/раунде ничего не делает.
            ConsentService.RequestConsent(player);

            var nameChangerModule = Modules.OfType<NameChangerModule>().FirstOrDefault();
            nameChangerModule?.CheckNameChange(player);

            return HookResult.Continue;
        }

        /// <summary>
        /// Генерирует случайный 8-символьный ID матча из безопасного алфавита
        /// (без визуально похожих символов вроде 0/O, 1/I).
        /// </summary>
        private string GenerateMatchId()
        {
            var chars = new char[8];
            for (int i = 0; i < 8; i++)
            {
                chars[i] = MatchIdAlphabet[_random.Next(MatchIdAlphabet.Length)];
            }
            return new string(chars);
        }
    }
}
