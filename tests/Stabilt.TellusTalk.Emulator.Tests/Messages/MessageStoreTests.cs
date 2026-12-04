using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Stabilt.TellusTalk.Emulator.Messages;
using Stabilt.TellusTalk.Emulator.Replies;
using Stabilt.TellusTalk.Emulator.Reports;
using Stabilt.TellusTalk.Emulator.Requests;
using Stabilt.TellusTalk.Emulator.Sending.Reading;

namespace Stabilt.TellusTalk.Emulator.Tests.Messages;

public sealed class MessageStoreTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 7, 22, 0, 0, TimeSpan.Zero));

    [Fact]
    public void The_newest_message_comes_first()
    {
        var store = Store();
        var first = Send(store, "Först");
        _time.Advance(TimeSpan.FromMinutes(1));
        var second = Send(store, "Sedan");

        store.List().Should().Equal(second, first);
    }

    [Fact]
    public void A_scheduled_message_is_listed_as_scheduled_until_it_falls_due_and_then_by_its_due_time()
    {
        var store = Store();
        var scheduled = Send(store, "Senare", scheduledSendTime: "2026-11-07T22:30:00Z");
        _time.Advance(TimeSpan.FromMinutes(10));
        var sent = Send(store, "Nu");

        store.List(MessageState.Scheduled).Should().Equal(scheduled);
        store.List(MessageState.Sent).Should().Equal(sent);

        _time.Advance(TimeSpan.FromMinutes(30));

        store.List(MessageState.Scheduled).Should().BeEmpty();
        store.List(MessageState.Sent).Should().Equal(scheduled, sent);
        store.Count(MessageState.Sent).Should().Be(2);
    }

    [Fact]
    public void A_scheduled_e_mail_is_listed_as_scheduled_until_it_falls_due_and_then_as_sent()
    {
        var store = Store();
        var email = Send(store, "Shipped", to: "email:test.user@example.se", scheduledSendTime: "2026-11-07T22:30:00Z");

        store.List(MessageState.Scheduled).Should().Equal(email);
        store.List(MessageState.Sent).Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(31));

        store.List(MessageState.Scheduled).Should().BeEmpty();
        store.List(MessageState.Sent).Should().Equal(email);
    }

    [Fact]
    public void Messages_filter_by_recipient()
    {
        var store = Store();
        var wanted = Send(store, "Hej", to: "sms:+46701740605");
        Send(store, "Hej", to: "sms:+46701740606");

        store.List(to: "+46701740605").Should().Equal(wanted);
    }

    [Fact]
    public void Messages_filter_by_a_search_over_number_text_and_sender_ignoring_case()
    {
        var store = Store();
        var welcome = Send(store, "Välkommen till tjänsten!");
        Send(store, "Din kod är 482913");

        store.List(search: "välkommen").Should().Equal(welcome);
        store.List(search: "VÄLKOMMEN").Should().Equal(welcome);
        store.List(search: "740605").Should().HaveCount(2);
    }

    [Fact]
    public void A_job_larger_than_the_retention_limit_leaves_the_newest_messages()
    {
        var store = Store(retentionLimit: 3);
        var request = Request("""{"to":["sms:+46701740601","sms:+46701740602","sms:+46701740603","sms:+46701740604","sms:+46701740605"],"text":"Hej"}""");

        store.Add(Factory().Create([request], "tester", "{}", "application/json").Messages);

        store.List()
            .Select(message => message.To.Address)
            .Should().BeEquivalentTo(["+46701740603", "+46701740604", "+46701740605"]);
    }

    [Fact]
    public void A_message_is_found_removed_and_cleared_by_id()
    {
        var store = Store();
        var kept = Send(store, "Kvar");
        var removed = Send(store, "Borta");

        store.Find(kept.Id).Should().Be(kept);
        store.Remove(removed.Id).Should().BeTrue();
        store.Remove(removed.Id).Should().BeFalse();
        store.Find(removed.Id).Should().BeNull();

        store.Clear();

        store.List().Should().BeEmpty();
    }

    [Fact]
    public async Task Changes_announce_what_happened_to_the_store()
    {
        var store = Store();
        var cancellation = TestContext.Current.CancellationToken;
        await using var changes = store
            .Changes(cancellation)
            .GetAsyncEnumerator(cancellation);
        var next = changes.MoveNextAsync();

        var message = Send(store, "Hej");
        (await next).Should().BeTrue();
        changes.Current.Should().Be(new StoreChange("added"));

        store.Remove(message.Id);
        (await changes.MoveNextAsync()).Should().BeTrue();
        changes.Current.Should().Be(new StoreChange("removed"));

        store.Clear();
        (await changes.MoveNextAsync()).Should().BeTrue();
        changes.Current.Should().Be(new StoreChange("cleared"));
    }

    [Fact]
    public async Task A_scheduled_message_falling_due_is_announced_once()
    {
        var store = Store();
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Send(store, "Senare", scheduledSendTime: "2026-11-07T22:30:00Z");
        var changes = store
            .Changes(listening.Token)
            .GetAsyncEnumerator(listening.Token);
        var next = changes.MoveNextAsync();

        store.ReleaseDue();
        next.IsCompleted.Should().BeFalse();

        _time.Advance(TimeSpan.FromMinutes(31));
        store.ReleaseDue();
        (await next).Should().BeTrue();
        changes.Current.Should().Be(new StoreChange("due"));

        var after = changes.MoveNextAsync();
        store.ReleaseDue();
        after.IsCompleted.Should().BeFalse();

        await listening.CancelAsync();
        await FluentActions
            .Awaiting(async () => await after)
            .Should().ThrowAsync<OperationCanceledException>();
        await changes.DisposeAsync();
    }

    [Fact]
    public void A_report_is_handed_out_once_its_delay_has_passed_and_only_once()
    {
        var store = Store();
        var message = Send(store, "Hej", reportTo: "https://example.se/reports");
        Send(store, "Utan rapport");

        store.TakeDueReports(TimeSpan.FromSeconds(5)).Should().BeEmpty();
        _time.Advance(TimeSpan.FromSeconds(5));

        store.TakeDueReports(TimeSpan.FromSeconds(5)).Should().Equal(message);
        store.TakeDueReports(TimeSpan.FromSeconds(5)).Should().BeEmpty();
    }

    [Fact]
    public void A_message_due_at_the_end_of_time_is_never_due_for_a_report()
    {
        var store = Store();
        Send(store, "Aldrig", scheduledSendTime: "9999-12-31T23:59:59Z", reportTo: "https://example.se/reports");

        store.TakeDueReports(TimeSpan.FromSeconds(1)).Should().BeEmpty();
    }

    [Fact]
    public void Report_attempts_are_listed_oldest_first_whichever_was_recorded_first()
    {
        var store = Store();
        var message = Send(store, "Hej", reportTo: "https://example.se/reports");
        var earlier = Attempt(_time.GetUtcNow());
        var later = Attempt(_time.GetUtcNow().AddSeconds(5));

        store.AddReports(message.Id, [later]);
        store.AddReports(message.Id, [earlier]);

        store.Reports(message.Id).Should().Equal(earlier, later);
    }

    [Fact]
    public void Report_attempts_go_with_their_message()
    {
        var store = Store();
        var removed = Send(store, "Borta", reportTo: "https://example.se/reports");
        var cleared = Send(store, "Rensad", reportTo: "https://example.se/reports");
        store.AddReports(removed.Id, [Attempt(_time.GetUtcNow())]);
        store.AddReports(cleared.Id, [Attempt(_time.GetUtcNow())]);

        store.Remove(removed.Id);
        store.AddReports(removed.Id, [Attempt(_time.GetUtcNow())]);
        store.Clear();

        store.Reports(removed.Id).Should().BeEmpty();
        store.Reports(cleared.Id).Should().BeEmpty();
    }

    [Fact]
    public async Task A_recorded_report_is_announced()
    {
        var store = Store();
        var message = Send(store, "Hej", reportTo: "https://example.se/reports");
        var cancellation = TestContext.Current.CancellationToken;
        await using var changes = store
            .Changes(cancellation)
            .GetAsyncEnumerator(cancellation);
        var next = changes.MoveNextAsync();

        store.AddReports(message.Id, [Attempt(_time.GetUtcNow())]);

        (await next).Should().BeTrue();
        changes.Current.Should().Be(new StoreChange("reported"));
    }

    [Fact]
    public void A_reply_goes_with_its_message()
    {
        var store = Store();
        var removed = Send(store, "Borta");
        var cleared = Send(store, "Rensad");
        store.AddReply(Reply(removed.Id, _time.GetUtcNow()));
        store.AddReply(Reply(cleared.Id, _time.GetUtcNow()));

        store.Remove(removed.Id);
        store.AddReply(Reply(removed.Id, _time.GetUtcNow()));
        store.Replies(removed.Id).Should().BeEmpty();
        store.Replies(cleared.Id).Should().NotBeEmpty();
        store.Clear();

        store.Replies(cleared.Id).Should().BeEmpty();
    }

    [Fact]
    public async Task A_recorded_reply_is_announced()
    {
        var store = Store();
        var message = Send(store, "Hej");
        var cancellation = TestContext.Current.CancellationToken;
        await using var changes = store
            .Changes(cancellation)
            .GetAsyncEnumerator(cancellation);
        var next = changes.MoveNextAsync();

        store.AddReply(Reply(message.Id, _time.GetUtcNow()));

        (await next).Should().BeTrue();
        changes.Current.Should().Be(new StoreChange("replied"));
    }

    [Fact]
    public void Replies_are_listed_oldest_first()
    {
        var store = Store();
        var message = Send(store, "Hej");
        var earlier = Reply(message.Id, _time.GetUtcNow());
        var later = Reply(message.Id, _time.GetUtcNow().AddSeconds(5));

        store.AddReply(later);
        store.AddReply(earlier);

        store.Replies(message.Id).Should().Equal(earlier, later);
    }

    [Fact]
    public void A_send_identical_to_one_received_within_five_minutes_is_held_back_as_its_duplicate()
    {
        var store = Store();
        var first = Send(store, "Your code is 482913");
        _time.Advance(TimeSpan.FromSeconds(280));
        var second = Send(store, "Your code is 482913");

        second.DuplicateOf.Should().Be(first.Id);
        second.StateAt(_time.GetUtcNow()).Should().Be(MessageState.Blocked);
        store.List(MessageState.Sent).Should().Equal(first);
        store.List(MessageState.Blocked).Should().Equal(second);
    }

    [Fact]
    public void A_held_back_message_is_blocked_as_a_duplicate()
    {
        var store = Store();
        var first = Send(store, "Your code is 482913");
        var second = Send(store, "Your code is 482913");

        second.BlockedReason.Should().Be(BlockedReason.Duplicate);
        second.DuplicateOf.Should().Be(first.Id);
        first.BlockedReason.Should().BeNull();
    }

    [Fact]
    public void A_not_numeric_number_is_no_original_and_never_held_back()
    {
        var store = Store();
        var first = Send(store, "Your code is 482913", to: "sms:+4670174062X");
        var second = Send(store, "Your code is 482913", to: "sms:+4670174062X");

        first.BlockedReason.Should().Be(BlockedReason.NumberNotNumeric);
        second.BlockedReason.Should().Be(BlockedReason.NumberNotNumeric);
        second.DuplicateOf.Should().BeNull();
        store.List(MessageState.Blocked).Should().Equal(second, first);
    }

    [Fact]
    public async Task A_not_numeric_number_is_queued_for_a_blocked_report()
    {
        var store = Store();
        var notNumeric = Send(store, "Your code is 482913", to: "sms:+4670174062X");
        Send(store, "Your code is 482913");
        var held = Send(store, "Your code is 482913");
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var blocked = store
            .Blocked(listening.Token)
            .GetAsyncEnumerator(listening.Token);

        (await blocked.MoveNextAsync()).Should().BeTrue();
        blocked.Current.Should().Be(notNumeric);
        (await blocked.MoveNextAsync()).Should().BeTrue();
        blocked.Current.Should().Be(held);
        var next = blocked.MoveNextAsync();

        next.IsCompleted.Should().BeFalse();

        await listening.CancelAsync();
        await FluentActions
            .Awaiting(async () => await next)
            .Should().ThrowAsync<OperationCanceledException>();
        await blocked.DisposeAsync();
    }

    [Fact]
    public async Task A_scheduled_not_numeric_number_never_falls_due()
    {
        var store = Store();
        var scheduled = Send(
            store,
            "Later",
            to: "sms:+4670174062X",
            scheduledSendTime: "2026-11-07T22:10:00Z",
            reportTo: "https://example.se/reports");
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var changes = store
            .Changes(listening.Token)
            .GetAsyncEnumerator(listening.Token);
        var next = changes.MoveNextAsync();
        _time.Advance(TimeSpan.FromMinutes(20));

        store.ReleaseDue();

        scheduled.StateAt(_time.GetUtcNow()).Should().Be(MessageState.Blocked);
        scheduled.ShownAt.Should().Be(scheduled.ReceivedAt);
        store.TakeDueReports(TimeSpan.Zero).Should().BeEmpty();
        next.IsCompleted.Should().BeFalse();

        await listening.CancelAsync();
        await FluentActions
            .Awaiting(async () => await next)
            .Should().ThrowAsync<OperationCanceledException>();
        await changes.DisposeAsync();
    }

    [Fact]
    public async Task A_blocked_message_waits_for_a_reader_that_starts_later()
    {
        var store = Store();
        var cancellation = TestContext.Current.CancellationToken;
        Send(store, "Your code is 482913");
        var second = Send(store, "Your code is 482913");

        await using var blocked = store
            .Blocked(cancellation)
            .GetAsyncEnumerator(cancellation);
        var next = blocked.MoveNextAsync();

        next.IsCompleted.Should().BeTrue();
        (await next).Should().BeTrue();
        blocked.Current.Should().Be(second);
    }

    [Fact]
    public void A_send_identical_to_one_received_more_than_five_minutes_before_goes_out()
    {
        var store = Store();
        Send(store, "Your code is 482913");
        _time.Advance(TimeSpan.FromSeconds(320));
        var second = Send(store, "Your code is 482913");

        second.DuplicateOf.Should().BeNull();
    }

    [Fact]
    public void A_held_back_send_does_not_extend_the_window()
    {
        var store = Store();
        Send(store, "Hej");
        _time.Advance(TimeSpan.FromMinutes(3));
        Send(store, "Hej").DuplicateOf.Should().NotBeNull();
        _time.Advance(TimeSpan.FromSeconds(140));
        var third = Send(store, "Hej");

        third.DuplicateOf.Should().BeNull();
    }

    [Fact]
    public void Another_number_user_subject_or_text_is_no_duplicate()
    {
        var store = Store();
        Send(store, "Hej");
        _time.Advance(TimeSpan.FromMinutes(1));

        Send(store, "Hej", to: "sms:+46701740606").DuplicateOf.Should().BeNull();
        Send(store, "Hej", user: "other").DuplicateOf.Should().BeNull();
        Send(store, "Hej", subject: "Acme").DuplicateOf.Should().BeNull();
        Send(store, "hej").DuplicateOf.Should().BeNull();
        Send(store, "Hej ").DuplicateOf.Should().BeNull();
    }

    [Fact]
    public void The_header_and_a_number_written_with_spaces_do_not_tell_sends_apart()
    {
        var store = Store();
        var first = Send(store, "Hej");
        _time.Advance(TimeSpan.FromMinutes(1));

        Send(store, "Hej", header: "Header ").DuplicateOf.Should().Be(first.Id);
        Send(store, "Hej", to: "sms:+46 70 174 06 05").DuplicateOf.Should().Be(first.Id);
    }

    [Fact]
    public void An_empty_subject_is_the_same_as_none()
    {
        var store = Store();
        var first = Send(store, "Hej");

        Send(store, "Hej", subject: "").DuplicateOf.Should().Be(first.Id);
    }

    [Fact]
    public void One_number_twice_in_a_request_is_held_back_the_second_time()
    {
        var store = Store();
        var request = Request("""{"to":["sms:+46701740607","sms:+46701740607"],"text":"Hej"}""");

        var stored = store.Add(Factory().Create([request], "tester", "{}", "application/json").Messages);

        stored[1].DuplicateOf.Should().Be(stored[0].Id);
    }

    [Fact]
    public void A_send_scheduled_ahead_counts_from_when_it_was_received()
    {
        var store = Store();
        var scheduled = Send(store, "Hej", scheduledSendTime: "2026-11-07T22:11:00Z");

        Send(store, "Hej").DuplicateOf.Should().Be(scheduled.Id);
    }

    [Fact]
    public async Task A_held_back_scheduled_send_stays_blocked_and_never_falls_due()
    {
        var store = Store();
        var first = Send(store, "Hej");
        var held = Send(store, "Hej", scheduledSendTime: "2026-11-07T22:10:00Z");
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var changes = store
            .Changes(listening.Token)
            .GetAsyncEnumerator(listening.Token);
        var next = changes.MoveNextAsync();
        _time.Advance(TimeSpan.FromMinutes(15));

        store.ReleaseDue();

        held.StateAt(_time.GetUtcNow()).Should().Be(MessageState.Blocked);
        store.List(MessageState.Sent).Should().Equal(first);
        next.IsCompleted.Should().BeFalse();

        await listening.CancelAsync();
        await FluentActions
            .Awaiting(async () => await next)
            .Should().ThrowAsync<OperationCanceledException>();
        await changes.DisposeAsync();
    }

    [Fact]
    public void A_held_back_scheduled_send_is_listed_by_when_it_was_received()
    {
        var store = Store();
        Send(store, "Hej");
        _time.Advance(TimeSpan.FromMinutes(1));
        var scheduled = Send(store, "Hej", scheduledSendTime: "2026-11-07T22:30:00Z");
        _time.Advance(TimeSpan.FromMinutes(1));
        var immediate = Send(store, "Hej");

        scheduled.ShownAt.Should().Be(scheduled.ReceivedAt);
        store.List(MessageState.Blocked).Should().Equal(immediate, scheduled);
    }

    [Fact]
    public void A_send_identical_to_one_received_exactly_five_minutes_before_is_held_back()
    {
        var store = Store();
        var first = Send(store, "Hej");
        _time.Advance(TimeSpan.FromMinutes(5));

        Send(store, "Hej").DuplicateOf.Should().Be(first.Id);
    }

    [Fact]
    public void Of_two_sends_stored_in_the_opposite_order_the_later_stored_is_held_back()
    {
        var store = Store();
        var a = Create("Hej");
        _time.Advance(TimeSpan.FromSeconds(1));
        var b = Create("Hej");

        store.Add([b]);
        var stored = store.Add([a]).Single();

        stored.DuplicateOf.Should().Be(b.Id);
    }

    [Fact]
    public void A_duplicate_is_held_back_though_its_original_leaves_in_the_same_add()
    {
        var store = Store(retentionLimit: 1);
        var first = Send(store, "Hej");
        var second = Send(store, "Hej");

        second.DuplicateOf.Should().Be(first.Id);
        store.List().Should().Equal(second);
    }

    [Fact]
    public void Clearing_the_messages_forgets_what_could_hold_a_send_back()
    {
        var store = Store();
        Send(store, "Hej");
        store.Clear();

        Send(store, "Hej").DuplicateOf.Should().BeNull();
    }

    [Fact]
    public void With_holding_back_off_every_send_goes_out()
    {
        var store = Store(blockDuplicates: false);
        Send(store, "Hej").DuplicateOf.Should().BeNull();
        Send(store, "Hej").DuplicateOf.Should().BeNull();

        store.Count(MessageState.Blocked).Should().Be(0);
    }

    [Fact]
    public void A_held_back_message_is_not_handed_out_for_an_automatic_report()
    {
        var store = Store();
        var first = Send(store, "Hej", reportTo: "https://example.se/reports");
        Send(store, "Hej", reportTo: "https://example.se/reports");
        _time.Advance(TimeSpan.FromSeconds(2));

        store.TakeDueReports(TimeSpan.FromSeconds(1)).Should().Equal(first);
    }

    [Fact]
    public void An_sms_and_an_mms_to_the_same_number_do_not_hold_each_other_back()
    {
        var store = Store();
        var sms = Send(store, "Hej", to: "sms:+46701740605");
        var mms = Send(store, "Hej", to: "mms:+46701740605");
        _time.Advance(TimeSpan.FromMinutes(1));
        var again = Send(store, "Hej", to: "sms:+46701740605");

        mms.DuplicateOf.Should().BeNull();
        again.DuplicateOf.Should().Be(sms.Id);
    }

    [Fact]
    public void An_mms_holds_back_no_later_sms_to_the_same_number()
    {
        var store = Store();
        Send(store, "Hej", to: "mms:+46701740605");

        Send(store, "Hej", to: "sms:+46701740605").DuplicateOf.Should().BeNull();
    }

    [Fact]
    public void A_message_on_another_channel_is_never_held_back()
    {
        var store = Store();
        var first = Send(store, "Hej", to: "email:test.user@example.se");
        _time.Advance(TimeSpan.FromMinutes(1));
        var second = Send(store, "Hej", to: "email:test.user@example.se");

        first.DuplicateOf.Should().BeNull();
        second.DuplicateOf.Should().BeNull();
    }

    [Fact]
    public void A_message_on_another_channel_is_not_handed_out_for_an_automatic_report()
    {
        var store = Store();
        Send(store, "Hej", to: "email:test.user@example.se", reportTo: "https://example.se/reports");
        var sms = Send(store, "Hej", reportTo: "https://example.se/reports");
        _time.Advance(TimeSpan.FromSeconds(2));

        store.TakeDueReports(TimeSpan.FromSeconds(1)).Should().Equal(sms);
    }

    [Fact]
    public void A_user_keeps_one_reply_number_for_a_recipient()
    {
        var store = Store(replyNumbers: "+46701740698, +46701740697");

        var first = Send(store, "Your code is 482913");
        var second = Send(store, "Your code is 551204");

        first.Sms!.Sender.Display.Should().Be("+46701740698");
        second.Sms!.Sender.Display.Should().Be("+46701740698");
    }

    [Fact]
    public void Another_user_is_shown_the_next_free_reply_number_for_the_same_recipient()
    {
        var store = Store(replyNumbers: "+46701740698, +46701740697");

        var tester = Send(store, "Your code is 482913");
        var other = Send(store, "Your code is 482913", user: "other");
        var otherElsewhere = Send(store, "Your code is 482913", to: "sms:+46701740606", user: "other");

        tester.Sms!.Sender.Display.Should().Be("+46701740698");
        other.Sms!.Sender.Display.Should().Be("+46701740697");
        otherElsewhere.Sms!.Sender.Display.Should().Be("+46701740698");
    }

    [Fact]
    public void Clearing_the_messages_lets_every_pair_start_over()
    {
        var store = Store(replyNumbers: "+46701740698, +46701740697");
        var before = Send(store, "Your code is 482913");

        store.Clear();
        var after = Send(store, "Your code is 482913", user: "other");

        before.Sms!.Sender.Display.Should().Be("+46701740698");
        after.Sms!.Sender.Display.Should().Be("+46701740698");
    }

    [Fact]
    public void A_number_the_request_names_holds_no_reply_number()
    {
        var store = Store(replyNumbers: "+46701740698, +46701740697");
        Send(store, "Your code is 482913", user: "other", originatorNumber: "+46701740698");

        var tester = Send(store, "Your code is 482913");

        tester.Sms!.Sender.Display.Should().Be("+46701740698");
    }

    [Fact]
    public void Two_messages_of_one_add_from_one_user_to_one_recipient_share_its_reply_number()
    {
        var store = Store(replyNumbers: "+46701740698, +46701740697");

        var stored = store.Add([Create("Your code is 482913"), Create("Your code is 551204")]);

        stored
            .Select(message => message.Sms!.Sender.Display)
            .Should().Equal("+46701740698", "+46701740698");
    }

    [Fact]
    public void A_message_of_one_add_sees_the_number_an_earlier_one_took()
    {
        var store = Store(replyNumbers: "+46701740698, +46701740697");

        var stored = store.Add([Create("Your code is 482913", user: "other"), Create("Your code is 551204")]);

        stored
            .Select(message => message.Sms!.Sender.Display)
            .Should().Equal("+46701740698", "+46701740697");
    }

    private static Reply Reply(string messageId, DateTimeOffset at) =>
        new(Guid.NewGuid().ToString("N"), messageId, at, "+46701740605", "JA", []);

    private static ReportAttempt Attempt(DateTimeOffset at) =>
        new(at, ReportStatus.Delivered, "https://example.se/reports", Sent: true, "200 OK", FailedReason: null);

    private MessageStore Store(int retentionLimit = 1000, bool blockDuplicates = true, string? replyNumbers = null) =>
        new(_time, Options.Create(new EmulatorOptions
        {
            RetentionLimit = retentionLimit,
            BlockDuplicates = blockDuplicates,
            ReplyNumbers = replyNumbers,
        }));

    private MessageFactory Factory() =>
        new(_time, Options.Create(new EmulatorOptions()));

    private Message Create(
        string text,
        string to = "sms:+46701740605",
        string? scheduledSendTime = null,
        string? reportTo = null,
        string? subject = null,
        string user = "tester",
        string? header = null,
        string? originatorNumber = null)
    {
        var fields = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["to"] = to,
            ["text"] = text,
            ["scheduled_send_time"] = scheduledSendTime,
        };
        if (reportTo is not null)
        {
            fields["report_to"] = reportTo;
        }

        if (subject is not null)
        {
            fields["subject"] = subject;
        }

        if (header is not null)
        {
            fields["sms_header"] = header;
        }

        if (originatorNumber is not null)
        {
            fields["sms_originator_number"] = originatorNumber;
        }

        var json = JsonSerializer.Serialize(fields);

        return Factory()
            .Create([Request(json)], user, json, "application/json")
            .Messages
            .Single();
    }

    private Message Send(
        MessageStore store,
        string text,
        string to = "sms:+46701740605",
        string? scheduledSendTime = null,
        string? reportTo = null,
        string? subject = null,
        string user = "tester",
        string? header = null,
        string? originatorNumber = null) =>
        store
            .Add([Create(text, to, scheduledSendTime, reportTo, subject, user, header, originatorNumber)])
            .Single();

    private static SendRequest Request(string json)
    {
        using var document = JsonDocument.Parse(json);

        return SendRequestReader.Read(document.RootElement).Should().BeOfType<Accepted>().Subject.Request;
    }
}
