using DoWar.Core;
using DoWar.Game.Contracts;

namespace DoWar.Client.Local;

public sealed class LocalGameSession : IGameSession
{
    private GameEngine? engine;
    private bool[] bots = [];
    private bool useHandoff;
    private bool awaitingHandoff;

    public GameSnapshot? Snapshot => engine?.View(
        !awaitingHandoff && !bots[engine.ActiveSeat] ? engine.ActiveSeat : null, awaitingHandoff);

    public void Start(GameOptions options)
    {
        var newMatch = new GameEngine(options);
        bots = options.Seats.Select(seat => seat.IsBot).ToArray();
        useHandoff = bots.Count(isBot => !isBot) > 1;
        engine = newMatch;
        awaitingHandoff = useHandoff && !bots[newMatch.ActiveSeat];
    }

    public void AcknowledgeHandoff() => awaitingHandoff = false;

    public CommandResult Send(GameCommand command)
    {
        if (engine is null || awaitingHandoff || bots[engine.ActiveSeat])
            return new(false, "Aguarde a abertura do seu turno.");

        return Apply(command);
    }

    public bool AdvanceBot()
    {
        if (engine is null || engine.IsFinished || !bots[engine.ActiveSeat])
            return false;

        var botView = engine.View(engine.ActiveSeat);
        var command = BotStrategy.Choose(botView);
        var result = Apply(command);
        if (!result.Accepted) throw new InvalidOperationException(result.Error);
        return true;
    }

    private CommandResult Apply(GameCommand command)
    {
        var match = engine!;
        var oldSeat = match.ActiveSeat;
        var result = match.Apply(oldSeat, command);
        if (result.Accepted && command.Kind == CommandKind.EndTurn && !match.IsFinished)
        {
            awaitingHandoff = useHandoff && !bots[match.ActiveSeat];
        }
        return result;
    }
}
