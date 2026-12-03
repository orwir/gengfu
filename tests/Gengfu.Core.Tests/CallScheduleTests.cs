using Gengfu.Core.Settings;

namespace Gengfu.Core.Tests;

public class CallScheduleTests
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    private readonly FakeTimeSource _time = new();
    private readonly MatchClock _clock;
    private readonly CallSchedule _schedule;

    public CallScheduleTests()
    {
        _clock = new MatchClock(_time);
        _schedule = new CallSchedule(_clock, [MatchEvent.Jungle], CallSchedule.DefaultLead);
    }

    private Call First => _schedule.Calls[0];

    [Fact]
    public void The_GvG_preset_calls_each_jungle_spawn_30_s_ahead()
    {
        Assert.Equal(
            new[] { "25:00", "20:00", "15:00", "10:00", "05:00" },
            _schedule.Calls.Select(call => MatchClock.Format(call.Spawn)));
        Assert.Equal(
            new[] { "25:30", "20:30", "15:30", "10:30", "05:30" },
            _schedule.Calls.Select(call => MatchClock.Format(call.At)));
        Assert.Same(_clock, _schedule.Clock);
    }

    [Fact]
    public void A_whole_match_makes_each_call_once_when_the_clock_shows_its_time()
    {
        // 97 ms never lands on a call time, so each call is seen a little after the clock reaches it.
        var tick = TimeSpan.FromMilliseconds(97);
        var made = new List<(Call Call, TimeSpan GameTime)>();

        _clock.Start();
        while (_clock.State == ClockState.Running)
        {
            made.AddRange(_schedule.TakeDue().Select(call => (call, _clock.GameTime)));
            _time.Advance(tick);
        }
        made.AddRange(_schedule.TakeDue().Select(call => (call, _clock.GameTime)));

        Assert.Equal(_schedule.Calls, made.Select(m => m.Call));
        Assert.All(made, m => Assert.InRange(m.Call.At - m.GameTime, TimeSpan.Zero, tick));
    }

    [Fact]
    public void A_call_fires_once_when_the_clock_reaches_its_time()
    {
        _clock.Start();

        RunTo(First.At + TimeSpan.FromTicks(1));
        Assert.Empty(_schedule.TakeDue());

        _time.Advance(TimeSpan.FromTicks(1));
        Assert.Equal(new[] { First }, _schedule.TakeDue());

        _time.Advance(Tick);
        Assert.Empty(_schedule.TakeDue());
    }

    [Fact]
    public void A_correction_moves_every_call_still_ahead()
    {
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(26));

        // The game shows 26:10, so every call is due 10 s later than the clock had it.
        _clock.Move(TimeSpan.FromSeconds(10));
        var corrected = _time.Now;
        var firedAfter = new List<TimeSpan>();
        while (_clock.State == ClockState.Running)
        {
            if (_schedule.TakeDue().Count > 0)
            {
                firedAfter.Add(_time.Now - corrected);
            }
            _time.Advance(Tick);
        }

        Assert.Equal(new[] { 40, 340, 640, 940, 1240 }.Select(s => TimeSpan.FromSeconds(s)), firedAfter);
    }

    [Fact]
    public void A_jump_back_re_arms_a_call()
    {
        _clock.Start();
        RunTo(First.At);
        Assert.Single(_schedule.TakeDue());

        // Back above the call's time while it is still calling: it is the next call again at once.
        _time.Advance(TimeSpan.FromSeconds(1));
        _clock.Move(TimeSpan.FromSeconds(10));
        Assert.Empty(_schedule.TakeDue());
        Assert.Equal(CallState.Next, _schedule.StateOf(First));

        RunTo(First.At);
        Assert.Equal(new[] { First }, _schedule.TakeDue());
    }

    [Fact]
    public void A_jump_past_a_call_fires_it_at_once_while_its_spawn_is_ahead()
    {
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(25, 35));
        Assert.Empty(_schedule.TakeDue());

        _clock.Move(TimeSpan.FromSeconds(-15));
        Assert.Equal(new[] { First }, _schedule.TakeDue());

        // Calling is timed from the late call itself, not from the time it was due.
        _time.Advance(CallSchedule.CallingFor - TimeSpan.FromTicks(1));
        _schedule.TakeDue();
        Assert.Equal(CallState.Calling, _schedule.StateOf(First));
    }

    [Fact]
    public void A_jump_past_a_spawn_drops_its_call_and_shows_it_not_sent()
    {
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(25, 35));
        Assert.Empty(_schedule.TakeDue());

        _clock.Move(TimeSpan.FromSeconds(-40));

        Assert.Empty(_schedule.TakeDue());
        Assert.Equal(CallState.NotSent, _schedule.StateOf(First));
    }

    [Fact]
    public void A_dropped_call_fires_once_a_correction_brings_its_spawn_back_ahead()
    {
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(26, 20));
        Assert.Empty(_schedule.TakeDue());

        // An overshoot to 24:20 passes the spawn; the fix to 25:20 is back inside the 30 s before it.
        _clock.Move(TimeSpan.FromMinutes(-2));
        Assert.Empty(_schedule.TakeDue());
        _clock.Move(TimeSpan.FromMinutes(1));

        Assert.Equal(new[] { First }, _schedule.TakeDue());
    }

    [Fact]
    public void States_follow_the_match()
    {
        _schedule.TakeDue();
        Assert.Equal(new[] { CallState.Later, CallState.Later, CallState.Later, CallState.Later, CallState.Later }, States());

        _clock.Start();
        _schedule.TakeDue();
        Assert.Equal(new[] { CallState.Next, CallState.Later, CallState.Later, CallState.Later, CallState.Later }, States());

        RunTo(First.At);
        _schedule.TakeDue();
        Assert.Equal(new[] { CallState.Calling, CallState.Next, CallState.Later, CallState.Later, CallState.Later }, States());

        _time.Advance(CallSchedule.CallingFor - TimeSpan.FromTicks(1));
        _schedule.TakeDue();
        Assert.Equal(CallState.Calling, _schedule.StateOf(First));

        _time.Advance(TimeSpan.FromTicks(1));
        _schedule.TakeDue();
        Assert.Equal(new[] { CallState.Called, CallState.Next, CallState.Later, CallState.Later, CallState.Later }, States());

        // The match runs to its end, each call made on the way.
        while (_clock.State == ClockState.Running)
        {
            _time.Advance(Tick);
            _schedule.TakeDue();
        }
        Assert.Equal(ClockState.Over, _clock.State);
        Assert.All(States(), state => Assert.Equal(CallState.Called, state));
    }

    [Fact]
    public void Stop_silences_every_call_and_Start_re_arms_them()
    {
        _clock.Start();
        RunTo(First.At);
        Assert.Single(_schedule.TakeDue());

        _clock.Stop();
        Assert.Empty(_schedule.TakeDue());
        Assert.All(States(), state => Assert.Equal(CallState.Later, state));

        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Empty(_schedule.TakeDue());

        _clock.Start();
        RunTo(First.At);
        Assert.Equal(new[] { First }, _schedule.TakeDue());
    }

    [Fact]
    public void Nothing_fires_while_the_clock_is_idle()
    {
        // A call timed above 35:00 is already reached by the idle clock's 35:00.
        var schedule = new CallSchedule(_clock, [new MatchEvent { Spawns = [TimeSpan.FromMinutes(34, 50)] }], CallSchedule.DefaultLead);

        Assert.Empty(schedule.TakeDue());

        _clock.Start();
        Assert.Equal(schedule.Calls, schedule.TakeDue());
    }

    [Fact]
    public void Every_spawn_of_every_event_gets_a_call_soonest_first_whatever_the_order_written()
    {
        var boss = new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(18), TimeSpan.FromMinutes(28)], Text = "Boss in thirty seconds" };
        var supply = new MatchEvent { Name = "Supply", Spawns = [TimeSpan.FromMinutes(20)] };
        var schedule = new CallSchedule(_clock, [new MatchEvent { Spawns = [.. CallSchedule.GvgSpawns.Reverse()] }, boss, supply], CallSchedule.DefaultLead);

        Assert.Equal(
            new[] { "28:00 Boss", "25:00 ", "20:00 ", "20:00 Supply", "18:00 Boss", "15:00 ", "10:00 ", "05:00 " },
            schedule.Calls.Select(call => MatchClock.Format(call.Spawn) + " " + call.Event.Name));
        Assert.Equal(Enumerable.Range(0, 8), schedule.Calls.Select(call => call.Index));
        Assert.All(schedule.Calls, call => Assert.Equal(call.Spawn + CallSchedule.DefaultLead, call.At));

        _clock.Start();
        schedule.TakeDue();
        Assert.Equal(boss, Assert.Single(schedule.Calls, call => schedule.StateOf(call) == CallState.Next).Event);
    }

    [Fact]
    public void New_events_mid_match_keep_the_calls_already_made_or_not_sent()
    {
        _clock.Start();
        RunTo(First.At);
        Assert.Single(_schedule.TakeDue());
        RunTo(_schedule.Calls[1].At);
        _schedule.MarkNotSent(Assert.Single(_schedule.TakeDue()));
        RunTo(TimeSpan.FromMinutes(19));

        var boss = new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(22), TimeSpan.FromMinutes(12)] };
        _schedule.ChangeEvents([MatchEvent.Jungle, boss]);

        Assert.Equal(
            new[] { CallState.Called, CallState.NotSent, CallState.NotSent, CallState.Next, CallState.Later, CallState.Later, CallState.Later },
            States());
        Assert.Equal(new[] { null, "Boss", null, null, "Boss", null, null }, _schedule.Calls.Select(call => call.Event.Name));
        Assert.Empty(_schedule.TakeDue());
    }

    [Fact]
    public void A_call_that_fails_after_the_events_change_is_marked_where_it_now_stands()
    {
        _clock.Start();
        RunTo(First.At);
        var sending = Assert.Single(_schedule.TakeDue());

        // An event added ahead of it moves the jungle call down the list while it goes out.
        _schedule.ChangeEvents([new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(25.25)] }, MatchEvent.Jungle]);
        _schedule.MarkNotSent(sending);
        Assert.Equal(new[] { CallState.Next, CallState.NotSent }, States().Take(2));

        // A call whose event is gone marks nothing.
        _schedule.ChangeEvents([new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(25.25)] }]);
        _schedule.MarkNotSent(sending);
        Assert.Equal(CallState.Next, _schedule.StateOf(Assert.Single(_schedule.Calls)));
    }

    [Fact]
    public void A_renamed_event_s_calls_are_new_ones()
    {
        _clock.Start();
        RunTo(First.At);
        Assert.Single(_schedule.TakeDue());

        _schedule.ChangeEvents([MatchEvent.Jungle with { Name = "Forest" }]);

        Assert.Equal("Forest", First.Event.Name);
        Assert.Equal(new[] { First }, _schedule.TakeDue());
    }

    [Fact]
    public void An_event_edited_in_Settings_keeps_its_calls_renamed_too_while_an_added_one_starts_afresh()
    {
        var boss = new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(25)] };
        var schedule = new CallSchedule(_clock, [MatchEvent.Jungle, boss], CallSchedule.DefaultLead);
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(25, 30));
        Assert.Equal(2, schedule.TakeDue().Count);

        // The jungle renamed, Boss given another spawn, and a new event at the jungle's spawn.
        var forest = MatchEvent.Jungle with { Name = "Forest" };
        var bossMoved = boss with { Spawns = [TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(15)] };
        var added = new MatchEvent { Name = "New event", Spawns = [TimeSpan.FromMinutes(25)] };
        schedule.ChangeEvents([forest, bossMoved, added], [MatchEvent.Jungle, boss, null]);

        Assert.Equal(new[] { added }, schedule.TakeDue().Select(call => call.Event));
        Assert.Equal(
            new (string?, CallState)[] { ("Forest", CallState.Calling), ("Boss", CallState.Calling), ("New event", CallState.Calling) },
            schedule.Calls.Take(3).Select(call => (call.Event.Name, schedule.StateOf(call))));

        // A removed event's calls go with it; the ones left keep how they stood.
        schedule.ChangeEvents([bossMoved, added], [bossMoved, added]);
        Assert.Empty(schedule.TakeDue());
        Assert.Equal(new[] { "Boss", "New event", "Boss" }, schedule.Calls.Select(call => call.Event.Name));
    }

    [Fact]
    public void A_call_that_could_not_go_out_shows_as_not_sent_until_it_re_arms()
    {
        _clock.Start();
        RunTo(First.At);
        _schedule.MarkNotSent(Assert.Single(_schedule.TakeDue()));
        Assert.Equal(CallState.NotSent, _schedule.StateOf(First));

        _time.Advance(TimeSpan.FromMinutes(1));
        _schedule.TakeDue();
        Assert.Equal(CallState.NotSent, _schedule.StateOf(First));

        // A correction back above its time re-arms it, and it goes out again at its time.
        _clock.Move(TimeSpan.FromMinutes(2));
        Assert.Empty(_schedule.TakeDue());
        Assert.Equal(CallState.Next, _schedule.StateOf(First));
        RunTo(First.At);
        Assert.Equal(new[] { First }, _schedule.TakeDue());
        Assert.Equal(CallState.Calling, _schedule.StateOf(First));
    }

    [Fact]
    public void Only_a_made_call_can_be_not_sent()
    {
        _clock.Start();
        _schedule.TakeDue();

        _schedule.MarkNotSent(First);

        Assert.Equal(CallState.Next, _schedule.StateOf(First));
    }

    [Fact]
    public void Stop_clears_a_not_sent_call()
    {
        _clock.Start();
        RunTo(First.At);
        _schedule.MarkNotSent(Assert.Single(_schedule.TakeDue()));

        _clock.Stop();
        _schedule.TakeDue();
        Assert.Equal(CallState.Later, _schedule.StateOf(First));

        _clock.Start();
        _schedule.TakeDue();
        Assert.Equal(CallState.Next, _schedule.StateOf(First));
    }

    [Fact]
    public void An_event_s_own_lead_times_its_calls_a_new_shared_lead_moves_only_the_rest_and_at_one_time_the_sooner_spawn_goes_first()
    {
        var boss = new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(15)], Lead = TimeSpan.FromMinutes(1) };
        var schedule = new CallSchedule(_clock, [MatchEvent.Jungle, boss], CallSchedule.DefaultLead);

        // Soonest first by when each call goes out, so Boss's 15:00 comes before the jungle's.
        Assert.Equal(
            new[] { "26:00 Boss", "25:30 ", "20:30 ", "16:00 Boss", "15:30 ", "10:30 ", "05:30 " },
            schedule.Calls.Select(call => MatchClock.Format(call.At) + " " + call.Event.Name));

        schedule.ChangeLead(TimeSpan.FromSeconds(45));

        Assert.Equal(
            new[] { "26:00 Boss", "25:45 ", "20:45 ", "16:00 Boss", "15:45 ", "10:45 ", "05:45 " },
            schedule.Calls.Select(call => MatchClock.Format(call.At) + " " + call.Event.Name));
        Assert.Equal(Enumerable.Range(0, 7), schedule.Calls.Select(call => call.Index));

        // Of two calls going out at 26:00, the one for the sooner spawn comes first, whatever the events' order.
        var early = new MatchEvent { Name = "Early", Spawns = [TimeSpan.FromSeconds((25 * 60) + 15)] };
        schedule.ChangeEvents([MatchEvent.Jungle, boss, early]);
        Assert.Equal(
            new[] { "26:00 25:15 Early", "26:00 25:00 Boss" },
            schedule.Calls.Take(2).Select(call => $"{MatchClock.Format(call.At)} {MatchClock.Format(call.Spawn)} {call.Event.Name}"));
    }

    [Fact]
    public void A_whole_match_with_leads_of_their_own_makes_each_call_once_at_its_time_in_the_list_s_order()
    {
        var boss = new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(15)], Lead = TimeSpan.FromMinutes(1) };
        var supply = new MatchEvent { Name = "Supply", Spawns = [TimeSpan.FromMinutes(20, 20)], Lead = TimeSpan.FromSeconds(15) };
        var schedule = new CallSchedule(_clock, [MatchEvent.Jungle, boss, supply], CallSchedule.DefaultLead);
        var tick = TimeSpan.FromMilliseconds(97);
        var made = new List<(Call Call, TimeSpan GameTime)>();

        _clock.Start();
        while (_clock.State == ClockState.Running)
        {
            made.AddRange(schedule.TakeDue().Select(call => (call, _clock.GameTime)));
            _time.Advance(tick);
        }

        Assert.Equal(schedule.Calls, made.Select(m => m.Call));
        Assert.All(made, m => Assert.InRange(m.Call.At - m.GameTime, TimeSpan.Zero, tick));
    }

    [Fact]
    public void A_new_shared_lead_that_reorders_the_calls_keeps_each_call_s_state_and_makes_a_passed_one_at_once()
    {
        var boss = new MatchEvent { Name = "Boss", Spawns = [TimeSpan.FromMinutes(25)], Lead = TimeSpan.FromSeconds(45) };
        var schedule = new CallSchedule(_clock, [MatchEvent.Jungle, boss], CallSchedule.DefaultLead);
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(25, 45));
        Assert.Equal(boss, Assert.Single(schedule.TakeDue()).Event);
        RunTo(TimeSpan.FromMinutes(25, 40));

        // The jungle's 25:00 call moves to 26:00, above Boss's 25:45 and above the clock: it goes
        // out now, late, and Boss's made call stays made in its new place.
        schedule.ChangeLead(TimeSpan.FromMinutes(1));

        Assert.Equal(new[] { "26:00 ", "25:45 Boss" }, schedule.Calls.Take(2).Select(call => MatchClock.Format(call.At) + " " + call.Event.Name));
        Assert.Equal(CallState.Called, schedule.StateOf(schedule.Calls[1]));
        Assert.Equal(new[] { schedule.Calls[0] }, schedule.TakeDue());
        Assert.Empty(schedule.TakeDue());
    }

    [Fact]
    public void A_longer_lead_makes_a_call_at_once_when_the_clock_is_already_inside_its_new_time()
    {
        _clock.Start();
        RunTo(TimeSpan.FromMinutes(25, 40));
        Assert.Empty(_schedule.TakeDue());

        _schedule.ChangeLead(TimeSpan.FromSeconds(45));

        Assert.Equal(new[] { _schedule.Calls[0] }, _schedule.TakeDue());
    }

    [Fact]
    public void A_made_call_is_not_made_again_when_the_lead_changes()
    {
        _clock.Start();
        RunTo(First.At);
        Assert.Single(_schedule.TakeDue());
        _time.Advance(TimeSpan.FromSeconds(5));

        // 25:45 is above the clock at 25:25, and 25:15 below it: neither makes the call twice, and
        // the call never shows as coming again; the next one is next.
        _schedule.ChangeLead(TimeSpan.FromSeconds(45));
        Assert.Empty(_schedule.TakeDue());
        Assert.Equal(new[] { CallState.Called, CallState.Next }, States().Take(2));
        _schedule.ChangeLead(TimeSpan.FromSeconds(15));
        Assert.Empty(_schedule.TakeDue());
        Assert.Equal(new[] { CallState.Called, CallState.Next }, States().Take(2));
        RunTo(TimeSpan.FromMinutes(25, 10));
        Assert.Empty(_schedule.TakeDue());

        Assert.Equal(CallState.Called, _schedule.StateOf(_schedule.Calls[0]));
    }

    [Fact]
    public void Read_before_the_tick_makes_it_a_call_at_its_time_shows_as_next_not_as_lost()
    {
        _clock.Start();
        _schedule.TakeDue();

        RunTo(First.At);

        Assert.Equal(CallState.Next, _schedule.StateOf(First));
        Assert.Equal(new[] { First }, _schedule.TakeDue());
    }

    private IEnumerable<CallState> States() => _schedule.Calls.Select(_schedule.StateOf);

    // Lets the running clock count down, uncorrected, until it shows the given game time.
    private void RunTo(TimeSpan gameTime) => _time.Advance(_clock.GameTime - gameTime);
}
