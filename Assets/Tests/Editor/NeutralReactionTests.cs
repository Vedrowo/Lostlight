using NUnit.Framework;

// D43 (2026-11-29): on patrol, a far noise it only heard is investigated, not taken as knowing where the player is.
public class NeutralReactionTests
{
    const float HuntRange = 25f, CloseHear = 15f;
    static ScriptedStalkerBrain.NeutralReaction R(bool see, float seenDist, bool hear, float heardDist, bool ping = false) =>
        ScriptedStalkerBrain.ReactionInNeutral(see, seenDist, hear, heardDist, ping, HuntRange, CloseHear);

    [Test]
    public void Seen_HuntsClose_StalksFar()
    {
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Hunt, R(true, 20f, false, 0f));
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Stalk, R(true, 40f, false, 0f));
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Stalk, R(true, 40f, true, 40f), "sight wins over sound");
    }

    [Test]
    public void HeardOnly_HuntsClose_InvestigatesFar()
    {
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Hunt, R(false, 0f, true, 10f));
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Investigate, R(false, 0f, true, 40f));
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.None, R(false, 0f, false, 0f));
    }

    [Test]
    public void FarCandlePing_StillDrawsItInToStalk()
    {
        // D39: a candle pickup is meant to bring it to stalk the player.
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Stalk, R(false, 0f, true, 120f, ping: true));
        Assert.AreEqual(ScriptedStalkerBrain.NeutralReaction.Hunt, R(false, 0f, true, 10f, ping: true));
    }
}
