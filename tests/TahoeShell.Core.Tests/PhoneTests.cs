using System.Text;
using TahoeShell.Core.Phone;

namespace TahoeShell.Core.Tests;

public class PhoneTests
{
    private const string Connected = """{"ev":"state","state":"connected","phone":"Redmi Note 14","battery":82,"charging":true,"addr":"192.168.1.40"}""";

    private readonly PhoneFeed _feed = new();

    [Fact]
    public void State_line_fills_the_status()
    {
        Assert.True(_feed.Apply(Connected).Any);

        Assert.True(_feed.Running);
        Assert.True(_feed.Connected);
        Assert.Equal("Redmi Note 14", _feed.Phone);
        Assert.Equal("Bağlı, pil %82, şarj oluyor", PhoneText.Status(_feed));
    }

    [Fact]
    public void Notifications_are_newest_first_and_leave_with_the_phone()
    {
        _feed.Apply(Connected);
        _feed.Apply("""{"ev":"notifs","items":[{"key":"a","app":"WhatsApp","title":"Ayşe","text":"Selam","time":"2026-12-26T10:00:00+00:00"}]}""");
        var change = _feed.Apply("""{"ev":"notif","item":{"key":"b","app":"Gmail","title":"Fatura","text":"","time":"2026-12-26T11:00:00+00:00","icon":"C:\\x.png"},"news":true}""");

        Assert.Equal("b", change.Arrived?.Key);
        Assert.Equal(["b", "a"], _feed.Notifications.Select(n => n.Key));

        Assert.True(_feed.Apply("""{"ev":"notif.gone","key":"b"}""").Any);
        Assert.False(_feed.Apply("""{"ev":"notif.gone","key":"b"}""").Any);
        _feed.Apply("""{"ev":"state","state":"searching","phone":"Redmi Note 14"}""");
        Assert.Empty(_feed.Notifications);
        Assert.Equal("Aranıyor", PhoneText.Status(_feed));
    }

    [Fact]
    public void A_call_rings_until_the_phone_says_so_or_leaves()
    {
        const string call = """{"ev":"call","key":"c","app":"Telefon","name":"Ayşe","text":"0555","answer":true,"decline":false}""";
        _feed.Apply(Connected);
        _feed.Apply(call);
        _feed.Apply(call);
        Assert.Equal(new PhoneCall("c", "Telefon", "Ayşe", "0555", true, false), Assert.Single(_feed.Calls));

        Assert.True(_feed.Apply("""{"ev":"call.gone","key":"c"}""").Any);
        Assert.False(_feed.Apply("""{"ev":"call.gone","key":"c"}""").Any);
        _feed.Apply(call);
        _feed.Apply("""{"ev":"state","state":"searching","phone":"Redmi Note 14"}""");
        Assert.Empty(_feed.Calls);
        Assert.Equal("{\"id\":3,\"cmd\":\"call.decline\",\"key\":\"c\"}\n", Encoding.UTF8.GetString(PhoneRequests.Call(3, "c", answer: false)));
    }

    [Fact]
    public void Updated_notification_is_replaced_without_a_banner()
    {
        _feed.Apply(Connected);
        const string line = """{"ev":"notif","item":{"key":"a","app":"WhatsApp","title":"1","text":"","time":"2026-12-26T10:00:00+00:00"},"news":false}""";
        Assert.Null(_feed.Apply(line).Arrived);
        _feed.Apply(line.Replace("\"1\"", "\"2\""));
        Assert.Equal("2", Assert.Single(_feed.Notifications).Title);
    }

    [Fact]
    public void Running_transfer_stays_while_older_ones_drop_out()
    {
        _feed.Apply("""{"ev":"file","xfer":"t0","dir":"out","name":"film.mkv","state":"active","done":50,"size":200}""");
        for (int i = 1; i <= 6; i++)
            _feed.Apply($$"""{"ev":"file","xfer":"t{{i}}","dir":"in","name":"{{i}}.jpg","state":"done","done":1,"size":1}""");

        Assert.Equal(["t6", "t5", "t4", "t0"], _feed.Transfers.Select(t => t.Id));
        Assert.Equal("Gönderiliyor, %25", PhoneText.Transfer(_feed.Transfers[^1]));
    }

    [Fact]
    public void Panel_shows_running_then_next_in_line_then_ended()
    {
        void File(string id, string state) => _feed.Apply($$"""{"ev":"file","xfer":"{{id}}","dir":"out","name":"a","state":"{{state}}","done":0}""");
        File("old", "done");
        for (int i = 0; i < 6; i++) File("t" + i, "waiting");
        File("t0", "active");

        Assert.Equal(["t0", "t1", "t2", "t3"], _feed.Shown.Select(t => t.Id));
        Assert.Equal(6, _feed.Transfers.Count(t => !t.Ended));

        for (int i = 0; i < 6; i++) File("t" + i, "failed");
        Assert.Equal(4, _feed.Transfers.Count);
        _feed.Forget(_feed.Transfers[0].Id);
        Assert.Equal(3, _feed.Shown.Count);
    }

    [Fact]
    public void Problem_ends_with_the_state_but_the_unpair_warning_stays()
    {
        _feed.Apply("""{"id":1,"ok":false,"error":"offline"}""");
        _feed.Apply(Connected);
        Assert.Null(_feed.Problem);

        _feed.Apply("""{"id":2,"ok":true,"told":false}""");
        _feed.Apply("""{"ev":"state","state":"unpaired"}""");
        Assert.Equal("Eşleşmeyi telefondan da kaldırın", PhoneText.Problem(_feed.Problem));
        _feed.Apply("""{"id":3,"ok":true}""");
        Assert.Null(_feed.Problem);
    }

    [Fact]
    public void Qr_lives_only_while_pairing()
    {
        _feed.Apply("""{"ev":"state","state":"pairing"}""");
        _feed.Apply("""{"ev":"pair","uri":"kopru://pair?x","rows":["11","01"],"expires":"2026-12-26T10:00:00+00:00"}""");
        Assert.Equal(["11", "01"], _feed.Qr);
        _feed.Apply(Connected);
        Assert.Null(_feed.Qr);
    }

    [Fact]
    public void Failed_request_is_remembered_until_the_next_good_one()
    {
        _feed.Apply("""{"id":4,"ok":false,"error":"offline"}""");
        Assert.Equal("Telefon bağlı değil", PhoneText.Problem(_feed.Problem));
        _feed.Apply("""{"id":5,"ok":true}""");
        Assert.Null(_feed.Problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[1]")]
    [InlineData("{\"ev\":\"future\"}")]
    [InlineData("{\"ev\":\"pair\",\"rows\":7}")]
    [InlineData("{\"ev\":\"notifs\",\"items\":[1]}")]
    [InlineData("{\"ev\":\"notif\",\"item\":{\"key\":\"a\",\"time\":\"dün\"}}")]
    public void Unknown_or_broken_line_changes_nothing(string line)
    {
        _feed.Apply(Connected);
        Assert.False(_feed.Apply(line).Any);
        Assert.True(_feed.Connected);
    }

    [Fact]
    public void Requests_are_single_json_lines()
    {
        Assert.Equal("{\"id\":1,\"cmd\":\"pair\"}\n", Encoding.UTF8.GetString(PhoneRequests.Simple(1, "pair")));
        Assert.Equal("{\"id\":2,\"cmd\":\"send\",\"paths\":[\"C:\\\\a.txt\"]}\n", Encoding.UTF8.GetString(PhoneRequests.Send(2, [@"C:\a.txt"])));
        Assert.Equal("{\"id\":3,\"cmd\":\"ring\",\"on\":true}\n", Encoding.UTF8.GetString(PhoneRequests.Ring(3, true)));
    }

    [Fact]
    public void Endpoint_matches_the_names_of_the_agent()
    {
        Assert.Equal("kopru-v1", PhoneEndpoint.Of(@"C:\Users\x", null).PipeName);
        Assert.Equal("kopru-v1", PhoneEndpoint.Of(@"C:\Users\x", @"c:\users\X\.kopru\").PipeName);
        Assert.Matches("^kopru-v1-[0-9a-f]{16}$", PhoneEndpoint.Of(@"C:\Users\x", @"C:\deneme").PipeName);
    }

    [Fact]
    public void Dialog_result_is_split_into_paths()
    {
        Assert.Empty(FileDialogResult.Parse("\0\0"));
        Assert.Equal([@"C:\a b.txt"], FileDialogResult.Parse("C:\\a b.txt\0\0çöp"));
        Assert.Equal([@"C:\k\1.txt", @"C:\k\2.txt"], FileDialogResult.Parse("C:\\k\0" + "1.txt\0" + "2.txt\0\0"));
    }

    [Fact]
    public void Qr_path_joins_neighbours() => Assert.Equal("M0 0h2v1h-2zM3 0h1v1h-1zM1 1h1v1h-1z", PhoneDrawing.QrPath(["1101", "0100"]));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(54, 5)]
    [InlineData(100, 10)]
    public void Battery_step(int percent, int step) => Assert.Equal(step, PhoneDrawing.BatteryStep(percent));
}
