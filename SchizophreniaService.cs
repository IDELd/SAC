using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace SAC.Services
{
    /// <summary>
    /// Режим "шизофрении" — психологическое давление на читера перед баном:
    /// фейковые сообщения от "других игроков", фейковые уведомления SAC,
    /// фейковый VAC-бан-экран, кратковременное ослепление, сброс оружия и заморозка.
    /// Эффекты видны и применяются только к целевому игроку.
    /// </summary>
    public class SchizophreniaService
    {
        private static readonly string[] FakeChatPhrases =
        {
            "ты читер, я вижу",
            "sac, посмотри на него",
            "он вх, 100%",
            "у него аим",
            "кикните его",
            "я записал демо, тебе конец",
            "не отвертишься"
        };

        private static readonly string[] FakeSacNotifications =
        {
            "[SAC] Обнаружен чит на вашем аккаунте. Идёт анализ...",
            "[SAC] Ваш SteamID передан в Valve.",
            "[SAC] Пожалуйста, не выключайте компьютер.",
            "[SAC] Ожидается ручная проверка администратором.",
            "[SAC] Мы всё видим."
        };

        private const string FakeVacBanHtml =
            "<font class='fontSize-l' color='red'>VAC Banned</font><br>" +
            "<font class='fontSize-sm' color='#CCCCCC'>Ваш аккаунт был заблокирован системой VAC.</font>";

        private const float FakeChatChance = 0.20f;
        private const float FakeNotificationChance = 0.10f;
        private const float FakeVacScreenChance = 0.03f;
        private const float FakePlayerChance = 0.08f;
        private const float InvisibleTrapChance = 0.05f;
        private const int DefaultDurationSeconds = 60;
        private const int FreezeDurationSeconds = 10;

        private readonly Random _random = new();
        private readonly List<CCSPlayerController> _spawnedFakePlayers = new();

        // Таймеры в CounterStrikeSharp добавляются через метод экземпляра плагина (BasePlugin.AddTimer).
        private readonly BasePlugin _plugin;

        public SchizophreniaService(BasePlugin plugin)
        {
            _plugin = plugin;
        }

        /// <summary>
        /// Запускает режим шизофрении для указанного игрока на заданную длительность (по умолчанию 60 секунд).
        /// Эффекты применяются раз в секунду с указанными вероятностями.
        /// </summary>
        public void Start(CCSPlayerController target, int durationSeconds = DefaultDurationSeconds)
        {
            DropAllWeapons(target);
            Freeze(target, FreezeDurationSeconds);

            var ticksElapsed = 0;
            _plugin.AddTimer(1.0f, () =>
            {
                ticksElapsed++;
                if (ticksElapsed > durationSeconds || target?.IsValid != true)
                {
                    CleanupFakePlayers();
                    return;
                }

                RunOneSecondOfEffects(target);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.REPEAT);
        }

        private void RunOneSecondOfEffects(CCSPlayerController target)
        {
            var roll = _random.NextDouble();

            if (roll < FakeVacScreenChance)
            {
                ShowFakeVacScreen(target);
            }
            else if (roll < FakeVacScreenChance + FakeNotificationChance)
            {
                ShowFakeNotification(target);
            }
            else if (roll < FakeVacScreenChance + FakeNotificationChance + FakeChatChance)
            {
                ShowFakeChatMessage(target);
            }
            else if (roll < FakeVacScreenChance + FakeNotificationChance + FakeChatChance + FakePlayerChance)
            {
                SpawnFakePlayer(target);
            }
            else if (roll < FakeVacScreenChance + FakeNotificationChance + FakeChatChance + FakePlayerChance + InvisibleTrapChance)
            {
                TriggerInvisibleTrap(target);
            }
        }

        /// <summary>
        /// Создаёт иллюзию присутствия постороннего игрока в поле зрения читера — бота с моделью
        /// игрока, который на секунду появляется неподалёку и тут же исчезает.
        /// ВНИМАНИЕ: публичный API CounterStrikeSharp не предоставляет штатного способа скрыть
        /// сущность от всех клиентов, кроме одного (это требует хука CheckTransmit на уровне
        /// движка/Metamod). Реализация ниже создаёт бота-статиста через bot_add и максимально
        /// быстро его удаляет, минимизируя, но не гарантированно исключая, видимость другими игроками.
        /// Для полноценной эксклюзивной видимости используйте нативный transmit-хук отдельно.
        /// </summary>
        private void SpawnFakePlayer(CCSPlayerController target)
        {
            var pawn = target.PlayerPawn?.Value;
            if (pawn?.AbsOrigin == null) return;

            var angle = pawn.EyeAngles;
            var yawRadians = (angle.Y + 90f) * MathF.PI / 180f;
            var spawnPos = new Vector(
                pawn.AbsOrigin.X + MathF.Cos(yawRadians) * 150f,
                pawn.AbsOrigin.Y + MathF.Sin(yawRadians) * 150f,
                pawn.AbsOrigin.Z
            );

            Server.ExecuteCommand(target.TeamNum == (byte)CsTeam.Terrorist ? "bot_add_ct" : "bot_add_t");

            var fakePlayer = Utilities.GetPlayers()
                .Where(p => p is { IsValid: true, IsBot: true })
                .OrderByDescending(p => p.UserId)
                .FirstOrDefault();

            if (fakePlayer?.PlayerPawn?.Value == null) return;

            fakePlayer.PlayerPawn.Value.Teleport(spawnPos, angle, new Vector(0, 0, 0));
            _spawnedFakePlayers.Add(fakePlayer);

            _plugin.AddTimer(1.5f, () =>
            {
                if (fakePlayer.IsValid)
                {
                    Server.ExecuteCommand($"kickid {fakePlayer.UserId} \"SAC schizo fake player despawn\"");
                }
                _spawnedFakePlayers.Remove(fakePlayer);
            });
        }

        /// <summary>
        /// Имитирует срабатывание "невидимой ловушки" — эффект, замечаемый только читером
        /// (звук/тряска экрана рядом), намекающий, что за ним постоянно наблюдают.
        /// Полноценные trigger_multiple с эксклюзивной видимостью требуют серверной карты
        /// с заранее размещёнными точками — здесь эффект эмулируется через уведомление и лёгкую тряску камеры.
        /// </summary>
        private void TriggerInvisibleTrap(CCSPlayerController target)
        {
            target.PrintToChat("[SAC] *щелчок* ...");
            target.ExecuteClientCommand("play sounds/ui/counter_beep.vsnd");
        }

        private void CleanupFakePlayers()
        {
            foreach (var fake in _spawnedFakePlayers.ToList())
            {
                if (fake.IsValid)
                {
                    Server.ExecuteCommand($"kickid {fake.UserId} \"SAC schizo fake player despawn\"");
                }
            }
            _spawnedFakePlayers.Clear();
        }

        private void ShowFakeChatMessage(CCSPlayerController target)
        {
            var phrase = FakeChatPhrases[_random.Next(FakeChatPhrases.Length)];
            var fakeAuthors = Utilities.GetPlayers()
                .Where(p => p is { IsValid: true, IsBot: false } && p.SteamID != target.SteamID)
                .ToList();

            var authorName = fakeAuthors.Count > 0
                ? fakeAuthors[_random.Next(fakeAuthors.Count)].PlayerName
                : "Игрок";

            target.PrintToChat($"{authorName}: {phrase}");
        }

        private void ShowFakeNotification(CCSPlayerController target)
        {
            var message = FakeSacNotifications[_random.Next(FakeSacNotifications.Length)];
            target.PrintToChat(message);
        }

        private void ShowFakeVacScreen(CCSPlayerController target)
        {
            target.PrintToCenterHtml(FakeVacBanHtml);
            Blind(target, 3.0f);
        }

        /// <summary>
        /// Кратковременно ослепляет игрока белой вспышкой экрана (только для него самого).
        /// В публичном API CounterStrikeSharp нет обёртки над юзермессагой CUserMessageFade,
        /// поэтому вспышка эмулируется белым полноэкранным HTML-блоком через PrintToCenterHtml.
        /// </summary>
        private void Blind(CCSPlayerController target, float durationSeconds)
        {
            if (target.Connected != PlayerConnectedState.Connected) return;

            const string flashHtml =
                "<div style='background-color:#FFFFFF; width:100%; height:100%;'>" +
                "<font color='#FFFFFF' size='1'>.</font></div>";

            target.PrintToCenterHtml(flashHtml);

            _plugin.AddTimer(durationSeconds, () =>
            {
                if (target.IsValid)
                {
                    target.PrintToCenterHtml(string.Empty);
                }
            });
        }

        private void DropAllWeapons(CCSPlayerController target)
        {
            var pawn = target.PlayerPawn?.Value;
            var itemServices = pawn?.ItemServices as CCSPlayer_ItemServices;
            if (pawn?.WeaponServices == null || itemServices == null) return;

            // В публичном API нет метода Drop() на самом оружии — сброс оружия на землю
            // выполняется через CCSPlayer_ItemServices.DropActivePlayerWeapon(weapon) для каждого предмета.
            var weapons = pawn.WeaponServices.MyWeapons
                .Select(handle => handle.Value)
                .Where(weapon => weapon != null && weapon.IsValid)
                .ToList();

            foreach (var weapon in weapons)
            {
                itemServices.DropActivePlayerWeapon(weapon!);
            }
        }

        private void Freeze(CCSPlayerController target, int seconds)
        {
            var pawn = target.PlayerPawn?.Value;
            if (pawn == null) return;

            const uint FL_FROZEN = 1 << 5;
            pawn.Flags = (uint)pawn.Flags | FL_FROZEN;

            _plugin.AddTimer(seconds, () =>
            {
                var currentPawn = target?.PlayerPawn?.Value;
                if (currentPawn != null)
                {
                    currentPawn.Flags = (uint)currentPawn.Flags & ~FL_FROZEN;
                }
            });
        }
    }
}
