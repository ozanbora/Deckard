using Deckard.Core.Builds;
using Deckard.Perception.Builds;

namespace Deckard.Perception.Tests;

public class BuildMatcherTests
{
    // The ring tooltip (TooltipParserTests) has Maximum Life (1), Attack Speed (2), Crit Chance (3), Poison Resistance (4)
    // and the Virtuous aspect (6).
    private static BuildVariant Plan(params PlannedItem[] items) =>
        new("Endgame", 6, 70, items.ToDictionary(i => i.Slot), [], [], "", []);

    private static PlannedItem Ring(int slot, string key, long[] affixes, long[] aspects) =>
        new(slot, key, [.. affixes.Select(id => new PlannedAffix(id, false))], [], [.. aspects.Select(id => new PlannedAffix(id, false))]);

    [Fact]
    public void ScoresPlannedAffixesAndAspect()
    {
        // Wants Maximum Life and Thorns plus the Virtuous aspect; the item has life and the aspect, not Thorns.
        var plan = Plan(Ring(16, "Ring_Legendary_Generic_008", [1, 9, 999], [6]));

        var result = BuildMatcher.Compare(TooltipParserTests.ParseRing(), plan, TooltipParserTests.LoadCatalog());

        Assert.NotNull(result);
        Assert.Equal(0.75, result.Score); // (1 affix + aspect x2) / (2 known affixes + aspect x2); unknown id 999 ignored
        Assert.Equal(["S04_Life"], result.Found.Select(e => e.Keys[0]));
        Assert.Equal(["S04_Thorns"], result.Missing.Select(e => e.Keys[0]));
        Assert.True(result.AspectMatches);
    }

    [Fact]
    public void ScoresAListedItemLikeAReadOne()
    {
        // The same ring as a trade listing: life and attack speed by id, and the Virtuous aspect.
        var plan = Plan(Ring(16, "Ring_Legendary_Generic_008", [1, 9, 999], [6]));
        var catalog = TooltipParserTests.LoadCatalog();

        var listed = BuildMatcher.CompareListed("Ring", "Virtuous Ring", 6, [1, 2], plan, catalog);
        var read = BuildMatcher.Compare(TooltipParserTests.ParseRing(), plan, catalog);

        Assert.Equal(read?.Score, listed?.Score);
        Assert.Equal(["S04_Thorns"], listed?.Missing.Select(e => e.Keys[0]));
        Assert.Null(BuildMatcher.CompareListed("Amulet", "Some Amulet", null, [1], plan, catalog)); // nothing planned
    }

    [Fact]
    public void PicksTheBestFittingSlot()
    {
        // Two ring slots: a unique the item isn't, and a legendary it fits.
        var plan = Plan(
            Ring(16, "Ring_Unique_Generic_001", [1], []),
            Ring(17, "Ring_Legendary_Generic_008", [1, 2], [6]));

        var result = BuildMatcher.Compare(TooltipParserTests.ParseRing(), plan, TooltipParserTests.LoadCatalog());

        Assert.Equal(17, result?.Planned.Slot);
        Assert.Equal(1.0, result?.Score);
    }

    [Fact]
    public void ADifferentUniqueScoresZero()
    {
        var plan = Plan(Ring(16, "Ring_Unique_Generic_001", [1, 2], []));

        var result = BuildMatcher.Compare(TooltipParserTests.ParseRing(), plan, TooltipParserTests.LoadCatalog());

        Assert.Equal(0, result?.Score);
        Assert.False(result?.SameUnique);
        Assert.Equal("Stone of Jordan", result?.PlannedName);
    }

    [Fact]
    public void NothingPlannedForThisItemType()
    {
        var plan = Plan(new PlannedItem(4, "Helm_Unique_Generic_005", [], [], []));

        Assert.Null(BuildMatcher.Compare(TooltipParserTests.ParseRing(), plan, TooltipParserTests.LoadCatalog()));
    }

    [Theory]
    [InlineData(0, true, ItemVerdict.Keep)]
    [InlineData(1, true, ItemVerdict.Craft)]   // enchant the missing affix
    [InlineData(0, false, ItemVerdict.Craft)]  // imprint the aspect
    [InlineData(1, false, ItemVerdict.Craft)]  // both
    [InlineData(2, true, ItemVerdict.Salvage)] // enchanting fixes only one
    public void ReachesAVerdictFromWhatTheItemLacks(int missing, bool aspect, ItemVerdict expected)
    {
        var catalog = TooltipParserTests.LoadCatalog();
        var life = catalog.FindById(1)!;
        var fit = new ItemComparison(Ring(16, "Ring_Legendary_Generic_008", [], []), "Ring", 0, [life], [.. Enumerable.Repeat(life, missing)], aspect, null);

        Assert.Equal(expected, fit.Verdict?.Verdict);
    }

    [Fact]
    public void ASetCharmIsToldByNameAndItsSet()
    {
        var catalog = Deckard.Core.Items.AffixCatalog.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            {
              "schemaVersion": 8, "game": "d4", "season": 15, "gameBuild": "3.2.1.73552", "locale": "enus", "classes": [], "entries": [
                { "kind": "setBonus", "keys": ["Phoba2"], "ids": [90], "name": "Phoba of the Nameless", "required": 2, "lines": ["+#% Damage"] },
                { "kind": "setBonus", "keys": ["Phoba3"], "ids": [91], "name": "Phoba of the Nameless", "required": 3, "lines": ["+#% Life"] }
              ],
              "items": {
                "Charm_Set_A_01": { "name": "Phoba's Eye", "type": "Charm", "set": "Phoba of the Nameless" },
                "Charm_Set_A_02": { "name": "Phoba's Hand", "type": "Charm", "set": "Phoba of the Nameless" },
                "Charm_Set_A_03": { "name": "Berú's Heart", "type": "Charm", "set": "Phoba of the Nameless" },
                "Charm_Set_B_01": { "name": "Linta of Abaddon's Flesh", "type": "Charm", "set": "Abaddon's Flesh" },
                "Seal_01": { "name": "Seal of the Diamond Mind", "type": "Seal", "magicType": 4, "setDiscount": 1, "charmSlots": 6 }
              }
            }
            """)));
        var plan = Plan(new PlannedItem(20, "Seal_01", [], [], []),
            new PlannedItem(21, "Charm_Set_A_01", [], [], []), new PlannedItem(22, "Charm_Set_A_02", [], [], []));
        const string uses = "Phoba of the Nameless (2 planned, for its 3-piece bonus with Seal of the Diamond Mind); 2 charms planned for Seal of the Diamond Mind's 6 slots";

        // The build's own charm, read with the game's stylised capitals split apart: compared against itself, kept.
        var own = BuildMatcher.CompareListed("Charm", "PH OBA'S HAND", null, [], plan, catalog);
        Assert.Equal(22, own?.Planned.Slot);
        Assert.Equal(ItemVerdict.Keep, own?.Verdict?.Verdict);

        // Another set's charm: says which set it is and which the build uses.
        var other = BuildMatcher.CompareListed("Charm", "Linta Of Abaddon's Flesh", null, [], plan, catalog);
        Assert.False(other?.SameUnique);
        Assert.Equal($"Abaddon's Flesh isn't a set this build uses; it uses {uses}.", other?.SetNote);
        Assert.Equal(ItemVerdict.Salvage, other?.Verdict?.Verdict);

        // A piece of the build's set that the build doesn't plan, its accent read or not.
        Assert.Equal($"Phoba of the Nameless is the build's set, but it plans Phoba's Eye, Phoba's Hand, not this piece. It uses {uses}.",
            BuildMatcher.CompareListed("Charm", "Beru's Heart", null, [], plan, catalog)?.SetNote);

        // The plan's charms have no affixes our data knows: the name match is the whole fit.
        Assert.Equal(1.0, own?.Score);
        Assert.StartsWith("Phoba's Hand, the build's set charm. ", own?.Verdict?.Reason);

        // Three planned pieces: the seal lets 2 reach the top (3-piece) bonus, so wear 2.
        var three = Plan(new PlannedItem(20, "Seal_01", [], [], []), new PlannedItem(21, "Charm_Set_A_01", [], [], []),
            new PlannedItem(22, "Charm_Set_A_02", [], [], []), new PlannedItem(23, "Charm_Set_A_03", [], [], []));
        Assert.EndsWith("it uses Phoba of the Nameless (3 planned, wear 2 for its 3-piece bonus with Seal of the Diamond Mind); 3 charms planned for Seal of the Diamond Mind's 6 slots.",
            BuildMatcher.CompareListed("Charm", "Phoba's Eye", null, [], three, catalog)?.SetNote);

        // A name that didn't read, the set read from the body: maybe a planned piece, so no verdict, only the set.
        var unread = BuildMatcher.Compare(new Deckard.Perception.Tooltips.ItemTooltip { Bounds = default, Name = "Nameless G", ItemType = "Charm", Set = "Phoba of the Nameless" }, plan, catalog);
        Assert.Null(unread?.Verdict);
        Assert.StartsWith("A Phoba of the Nameless piece, but its name didn't read; the build plans Phoba's Eye, Phoba's Hand.", unread?.SetNote);

        // A mythic seal is told by its name too: another seal can't be enchanted into it.
        var seal = BuildMatcher.CompareListed("Seal", "Vigorous Horadric Seal", null, [], plan, catalog);
        Assert.Equal((ItemVerdict.Salvage, "Not Seal of the Diamond Mind, the build's seal for this slot."), seal?.Verdict);
        Assert.Equal(ItemVerdict.Keep, BuildMatcher.CompareListed("Seal", "SEAL OF THE DIAMOND MIND", null, [], plan, catalog)?.Verdict?.Verdict);
    }

    [Fact]
    public void SalvagesAnotherUniqueAndKeepsTheBuildsOwn()
    {
        var planned = Ring(16, "Ring_Unique_Generic_001", [], []);
        Assert.Equal(ItemVerdict.Salvage, new ItemComparison(planned, "Stone of Jordan", 0, [], [], null, false).Verdict?.Verdict);
        Assert.Equal(ItemVerdict.Keep, new ItemComparison(planned, "Stone of Jordan", 1, [], [], null, true).Verdict?.Verdict);
        Assert.Null(new ItemComparison(Ring(16, "Ring_Legendary_Generic_008", [], []), "Ring", 0, [], [], null, null).Verdict);
    }
}
