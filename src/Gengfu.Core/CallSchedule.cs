using Gengfu.Core.Settings;

namespace Gengfu.Core;

/// <summary>How the calls list shows a call.</summary>
public enum CallState
{
    Later,
    Next,
    Calling,
    Called,

    /// <summary>
    /// Nobody heard it: it came due while Gengfu couldn't whisper, or the server said its whisper
    /// reached nobody (see <see cref="CallSchedule.MarkNotSent"/>), or a correction took the clock
    /// past its spawn first.
    /// </summary>
    NotSent,
}

/// <summary>A call: the event and the spawn it announces, and the game time it fires at.</summary>
/// <param name="Index">Its place in <see cref="CallSchedule.Calls"/>.</param>
public sealed record Call(int Index, MatchEvent Event, TimeSpan Spawn, TimeSpan At);

/// <summary>
/// Knows when each call fires: at its spawn plus its event's lead, its own or the shared one, in game
/// time, so a correction to the clock moves every call still ahead. Every spawn of every event gets
/// a call, soonest first. A call
/// fires once while the clock is between its time and its spawn: late if a correction lands the
/// clock there, since a late call still helps, but never after the spawn, when the mob is already
/// farmed. A correction back above its time re-arms it. A call whose spawn passed without it shows
/// as not sent: nobody heard it.
/// </summary>
public sealed class CallSchedule
{
    /// <summary>The GvG jungle spawns. The one at 30:00 gets no call: everyone leaves base then.</summary>
    public static IReadOnlyList<TimeSpan> GvgSpawns { get; } =
    [
        TimeSpan.FromMinutes(25),
        TimeSpan.FromMinutes(20),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(5),
    ];

    public static TimeSpan DefaultLead { get; } = TimeSpan.FromSeconds(30);

    /// <summary>How long a call shows as calling after it fires.</summary>
    public static TimeSpan CallingFor { get; } = TimeSpan.FromSeconds(3);

    private readonly MatchClock _clock;
    private IReadOnlyList<MatchEvent> _events;
    private Fired?[] _fired;
    private bool[] _notSent;

    /// <summary>
    /// Every lead must be longer than the app's tick: a call can fire only while the clock is between
    /// its time and its spawn. Validate them where they are read from settings.
    /// </summary>
    /// <param name="lead">The lead of every event without one of its own.</param>
    public CallSchedule(MatchClock clock, IReadOnlyList<MatchEvent> events, TimeSpan lead)
    {
        _clock = clock;
        _events = events;
        Lead = lead;
        Calls = CallsOf(events, lead);
        _fired = new Fired?[Calls.Count];
        _notSent = new bool[Calls.Count];
    }

    /// <summary>The lead of every event without one of its own.</summary>
    public TimeSpan Lead { get; private set; }

    /// <summary>The clock the calls are timed on.</summary>
    public MatchClock Clock => _clock;

    public IReadOnlyList<Call> Calls { get; private set; }

    /// <summary>
    /// The calls to make now, each returned once. Calls fire only here, so the app calls this on every
    /// tick, before it reads any state.
    /// </summary>
    public IReadOnlyList<Call> TakeDue()
    {
        var now = _clock.Time.Now;
        var idle = _clock.State == ClockState.Idle;
        var gameTime = _clock.GameTime;
        List<Call> due = [];
        foreach (var call in Calls)
        {
            if (idle || gameTime > ArmedAbove(call))
            {
                _fired[call.Index] = null;
                _notSent[call.Index] = false;
            }
            else if (_fired[call.Index] is null && gameTime > call.Spawn)
            {
                _fired[call.Index] = new Fired(now, gameTime);
                due.Add(call);
            }
        }
        return due;
    }

    /// <summary>
    /// Marks a call that came due but couldn't go out, or that nobody heard; it shows as not sent
    /// until it re-arms. The events may have changed while it was going out, so it is found among the
    /// calls as they are.
    /// </summary>
    public void MarkNotSent(Call call)
    {
        var index = call.Index < Calls.Count && SameCall(Calls[call.Index], call)
            ? call.Index
            : Calls.FirstOrDefault(now => SameCall(now, call))?.Index;
        if (index is { } at && _fired[at] is not null)
        {
            _notSent[at] = true;
        }
    }

    /// <summary>
    /// Moves the calls of every event without a lead of its own to their spawn plus the new lead,
    /// which may put them in another order. A call already made stays made.
    /// </summary>
    public void ChangeLead(TimeSpan lead)
    {
        Lead = lead;
        ChangeEvents(_events, _events);
    }

    /// <summary>
    /// Takes new events, mid-match too. A call the new events still make keeps how it stood: made
    /// stays made. An edit in Settings says which event each new one was, so a renamed event keeps
    /// its calls; without that, as when the settings file changes, a call is the one of an event of
    /// the same name at the same spawn.
    /// </summary>
    /// <param name="was">For each of the new events, the event it was before the edit; null for one added.</param>
    public void ChangeEvents(IReadOnlyList<MatchEvent> events, IReadOnlyList<MatchEvent?>? was = null)
    {
        var (calls, fired, notSent) = (Calls, _fired, _notSent);
        _events = events;
        Calls = CallsOf(events, Lead);
        _fired = new Fired?[Calls.Count];
        _notSent = new bool[Calls.Count];
        // The events are records, alike whenever their fields are, so each is told apart by reference.
        var before = new Dictionary<MatchEvent, MatchEvent?>(ReferenceEqualityComparer.Instance);
        for (var i = 0; was is not null && i < events.Count; i++)
        {
            before.TryAdd(events[i], was[i]);
        }
        foreach (var call in Calls)
        {
            var old = was is null
                ? calls.FirstOrDefault(prior => SameCall(prior, call))
                : calls.FirstOrDefault(prior => ReferenceEquals(prior.Event, before[call.Event]) && prior.Spawn == call.Spawn);
            if (old is not null)
            {
                _fired[call.Index] = fired[old.Index];
                _notSent[call.Index] = notSent[old.Index];
            }
        }
    }

    public CallState StateOf(Call call)
    {
        if (_clock.State == ClockState.Idle)
        {
            return CallState.Later;
        }
        if (_notSent[call.Index])
        {
            return CallState.NotSent;
        }
        // A made call stays made until it re-arms, wherever a new lead puts its time.
        if (_fired[call.Index] is { } fired)
        {
            return _clock.Time.Now - fired.Instant < CallingFor ? CallState.Calling : CallState.Called;
        }
        var gameTime = _clock.GameTime;
        if (gameTime <= call.Spawn)
        {
            return CallState.NotSent;
        }
        var behindAnother = Calls.Any(other => _fired[other.Index] is null && other.At < gameTime && other.At > call.At);
        return behindAnother ? CallState.Later : CallState.Next;
    }

    // Across a change of events, a call is the one of an event of the same name at the same spawn.
    private static bool SameCall(Call one, Call other) => one.Spawn == other.Spawn && one.Event.Name == other.Event.Name;

    // Soonest first as the clock counts down, by when each goes out, then by its spawn, so of calls
    // going out at once the sooner spawn's, the more pressing, goes first; at one time and spawn,
    // the events keep their order. With one lead for all, that is the spawns' order.
    private static IReadOnlyList<Call> CallsOf(IReadOnlyList<MatchEvent> events, TimeSpan lead) =>
    [
        .. events
            .SelectMany(matchEvent => matchEvent.Spawns.Select(spawn => (Event: matchEvent, Spawn: spawn, At: spawn + matchEvent.LeadOr(lead))))
            .OrderByDescending(call => call.At)
            .ThenByDescending(call => call.Spawn)
            .Select((call, index) => new Call(index, call.Event, call.Spawn, call.At)),
    ];

    // A made call re-arms once the clock is back above its time and above the time it fired at, so
    // a lead shortened after the call went out doesn't make it again.
    private TimeSpan ArmedAbove(Call call) =>
        _fired[call.Index] is { } fired && fired.GameTime > call.At ? fired.GameTime : call.At;

    private readonly record struct Fired(TimeSpan Instant, TimeSpan GameTime);
}
