using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.Protocol.Tests;

[Collection("airoha-timing")]
public class AirohaLeTests
{
    public AirohaLeTests()
    {
        AirohaUpdater.ReplyTimeout = TimeSpan.FromMilliseconds(400);
        AirohaUpdater.CommitTimeout = AirohaUpdater.PairCommitTimeout = TimeSpan.FromSeconds(3);
        AirohaUpdater.BackgroundPause = TimeSpan.Zero;
        AirohaUpdater.PingInterval = TimeSpan.FromMilliseconds(60);
    }

    private static byte[] Image()
    {
        var image = new byte[9 * 4096 + 700];
        new Random(17).NextBytes(image);
        return image;
    }

    private static FakeAirohaDevice Bud(byte[] image, string chip, byte role) =>
        new(image, 16) { NewGeneration = true, ChipName = chip, LeRole = role };

    private static (FakeAirohaDevice Agent, FakeAirohaDevice Partner) Pair(byte[] image, string chip = "MT2833")
    {
        var partner = Bud(image, chip, AirohaLeUpdater.RolePartner);
        var agent = Bud(image, chip, AirohaLeUpdater.RoleAgent);
        agent.LePartner = partner;
        return (agent, partner);
    }

    private static AirohaLeUpdater Open(bool background, params FakeAirohaDevice[] devices) => new(devices.Select(d =>
    {
        var link = new RaceLink(d.Start().Host);
        link.Start();
        return link;
    }).ToList(), background);

    [Theory]
    [InlineData("MT2822", true, 0x10)]
    [InlineData("MT2833", false, 0x11)]
    [InlineData("MT2855", true, 0x12)]
    public async Task Both_earbuds_are_written_over_their_own_links_and_the_agent_commits(string chip, bool background, int mode)
    {
        var image = Image();
        var (agent, partner) = Pair(image, chip);
        new Random(5).NextBytes(partner.Flash.AsSpan(0, 2 * 4096));
        var updater = Open(background, partner, agent);
        int last = 0;
        updater.Progress += (_, pct) => last = pct;

        await updater.TransferAsync(image, default);

        Assert.Empty(agent.Violations);
        Assert.Empty(partner.Violations);
        Assert.Equal((byte)mode, agent.StartMode);
        Assert.Equal(chip == "MT2855" ? 2 : 1, partner.MaxPagesSeen);
        Assert.True(agent.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.True(partner.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal((0x0311, 0x0311), (agent.State, partner.State));
        Assert.False(agent.Committed);
        Assert.Equal(100, last);
        await Task.Delay(300);
        Assert.True(agent.Pings > 0);

        await updater.CommitAsync(default);
        Assert.Equal((1, 0), (agent.PairCommits, partner.PairCommits));
        Assert.Empty(agent.Violations);
        Assert.Empty(partner.Violations);
        await updater.CloseAsync();
    }

    [Fact]
    public async Task A_single_headset_uses_the_single_commands()
    {
        var image = Image();
        var device = Bud(image, "MT2833", AirohaLeUpdater.RoleAgent);
        var updater = Open(true, device);
        await updater.TransferAsync(image, default);
        await updater.CommitAsync(default);
        Assert.Empty(device.Violations);
        Assert.Equal(0x0211, device.State);
        Assert.True(device.Committed);
        Assert.Contains(device.Received, p => p.Id == RaceId.FotaCommit);
        await updater.CloseAsync();
    }

    [Fact]
    public async Task An_earbud_that_drops_out_stops_both_and_nothing_is_installed()
    {
        var image = Image();
        var (agent, partner) = Pair(image);
        partner.HangUpOnProgram = true;
        var updater = Open(true, agent, partner);
        await Assert.ThrowsAnyAsync<Exception>(() => updater.TransferAsync(image, default));
        await Task.Delay(100);
        Assert.True(agent.Cancelled);
        Assert.False(partner.Cancelled);
        Assert.Equal(0, agent.PairCommits);
        Assert.NotEqual(0x0311, partner.State);
        await updater.CloseAsync();
    }

    [Fact]
    public async Task A_second_run_skips_what_is_already_there()
    {
        var image = Image();
        var (agent, partner) = Pair(image);
        image.CopyTo(agent.Flash, 0);
        image.AsSpan(0, 4 * 4096).CopyTo(partner.Flash);
        var updater = Open(true, agent, partner);
        await updater.TransferAsync(image, default);
        Assert.Equal(0, agent.ProgramCount);
        Assert.Equal((0, 5 * 16 + 3), (partner.EraseCount, partner.ProgramCount));
        Assert.True(partner.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        await updater.CloseAsync();
    }

    [Fact]
    public async Task Links_that_are_not_one_pair_or_not_a_supported_chip_are_refused()
    {
        var image = Image();
        async Task Refused<T>(string text, params FakeAirohaDevice[] devices) where T : Exception
        {
            var updater = Open(true, devices);
            Assert.Contains(text, (await Assert.ThrowsAsync<T>(() => updater.TransferAsync(image, default))).Message);
            Assert.All(devices, d => Assert.DoesNotContain(d.Received, p => p.Id == RaceId.FotaStart));
            await updater.CloseAsync();
        }
        await Refused<InvalidOperationException>("not the two halves", Bud(image, "MT2833", 0x40), Bud(image, "MT2833", 0x40));
        await Refused<InvalidOperationException>("secondary earbud", Bud(image, "MT2833", 0x20));
        await Refused<InvalidOperationException>("different kinds", Bud(image, "MT2833", 0x40), Bud(image, "MT2855", 0x20));
        await Refused<NotSupportedException>("MT2811", Bud(image, "MT2811", 0x40));
    }
}
