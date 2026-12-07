using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace SAC.Services
{
    /// <summary>
    /// Реализует показательную механику устранения активного читера: позади него спавнится
    /// неуязвимый бот с ником "SAC", принадлежащий враждебной команде, который мгновенно
    /// убивает читера выстрелом в голову и через 0.5 секунды исчезает.
    /// Используется только для ещё не забаненных, активных читеров.
    /// </summary>
    public class SacKillService
    {
        private const string BotName = "SAC";
        private const float SpawnOffsetUnits = 50f;
        private const float BotLifetimeSeconds = 0.5f;

        // Таймеры в CounterStrikeSharp добавляются через метод экземпляра плагина (BasePlugin.AddTimer),
        // а не через статический Server.AddTimer — поэтому сервису нужна ссылка на сам плагин.
        private readonly BasePlugin _plugin;

        public SacKillService(BasePlugin plugin)
        {
            _plugin = plugin;
        }

        /// <summary>
        /// Выполняет показательное убийство читера ботом "SAC".
        /// </summary>
        public void ExecuteSacKill(CCSPlayerController cheater)
        {
            var pawn = cheater.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) return;

            var origin = pawn.AbsOrigin;
            var angle = pawn.EyeAngles;

            // Смещение позиции спавна бота назад от направления взгляда читера.
            var yawRadians = angle.Y * MathF.PI / 180f;
            var back = new Vector(
                origin.X - MathF.Cos(yawRadians) * SpawnOffsetUnits,
                origin.Y - MathF.Sin(yawRadians) * SpawnOffsetUnits,
                origin.Z
            );

            var hostileTeam = cheater.TeamNum == (byte)CsTeam.Terrorist
                ? CsTeam.CounterTerrorist
                : CsTeam.Terrorist;

            var bot = SpawnSacBot(back, angle, hostileTeam);
            if (bot == null) return;

            // Мгновенное убийство читера выстрелом в голову от лица бота.
            KillCheaterAsHeadshot(cheater, bot);

            // Бот исчезает через 0.5 секунды после устранения читера.
            _plugin.AddTimer(BotLifetimeSeconds, () =>
            {
                RemoveSacBot(bot);
            });
        }

        /// <summary>
        /// Создаёт неуязвимого бота-исполнителя с именем "SAC" на указанной позиции.
        /// Фактическое создание управляемого ботом CCSPlayerController выполняется через
        /// консольные команды сервера (bot_add) с последующей телепортацией и переименованием,
        /// так как прямое создание валидного player-агента через CreateEntityByName не поддерживается
        /// публичным API CounterStrikeSharp.
        /// </summary>
        private CCSPlayerController? SpawnSacBot(Vector position, QAngle angle, CsTeam team)
        {
            var teamCommand = team == CsTeam.Terrorist ? "bot_add_t" : "bot_add_ct";
            Server.ExecuteCommand(teamCommand);

            // Бот появляется в конце списка игроков — берём последнего подключённого бота.
            var bot = Utilities.GetPlayers()
                .Where(p => p is { IsValid: true, IsBot: true })
                .OrderByDescending(p => p.UserId)
                .FirstOrDefault();

            if (bot?.PlayerPawn?.Value == null) return null;

            bot.PlayerName = BotName;
            Utilities.SetStateChanged(bot, "CCSPlayerController", "m_iszPlayerName");

            var botPawn = bot.PlayerPawn.Value;
            botPawn.Teleport(position, angle, new Vector(0, 0, 0));

            // Неуязвимость бота на время демонстрации.
            botPawn.TakesDamage = false;

            return bot;
        }

        /// <summary>
        /// Мгновенно "убивает" читера от лица бота, эмулируя точный выстрел в голову.
        /// </summary>
        private void KillCheaterAsHeadshot(CCSPlayerController cheater, CCSPlayerController bot)
        {
            var pawn = cheater.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid) return;

            pawn.CommitSuicide(false, true);
            Server.PrintToChatAll($"SAC убил {cheater.PlayerName} (headshot)");
        }

        private void RemoveSacBot(CCSPlayerController bot)
        {
            if (bot?.IsValid != true) return;
            Server.ExecuteCommand($"kickid {bot.UserId} \"SAC bot despawn\"");
        }
    }
}
