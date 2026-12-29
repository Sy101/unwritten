#if DEBUG
using RimWorld.Planet;

namespace Unwritten;

public partial class SelfTest
{
    private class QuestPart_Counter : QuestPartActivable
    {
        public string done = "Geese counted 3 / 7", alert;
        public override string ExpiryInfoPart => done;
        public override AlertReport AlertReport => alert != null;
        public override string AlertLabel => alert;
        public override string AlertExplanation => alert + ". Bring Goose Bob.";
        public void Start() => Enable(default);
    }

    private sealed class QuestPart_Broken : QuestPart_Counter
    {
        public override string DescriptionPart => throw new InvalidOperationException("broken quest");
        public override IEnumerable<GlobalTargetInfo> QuestLookTargets => throw new InvalidOperationException("broken quest");
        public override IEnumerable<Faction> InvolvedFactions => throw new InvalidOperationException("broken quest");
    }

    private sealed class UnreadablePawn : Pawn
    {
        public override string LabelShort => throw new InvalidOperationException("broken pawn");
    }

    private static IEnumerable QuestsInTheReport()
    {
        var manager = Find.QuestManager;
        foreach (var old in manager.QuestsListForReading.ToList()) manager.Remove(old);
        var scan = new Scan();
        while (!scan.Tick()) yield return 0;
        string Section() => ReportOf(scan).Split("\n--- ACTIVE QUESTS (")[1].Split("---\n", 2)[1].Split("\n\n--- ")[0];
        string LineOf(Quest quest) => Section().Split('\n').FirstOrDefault(line => line.StartsWith(Text.Clean(quest.name, 60) + " (")) ?? "";
        string Asked(string name) => Briefing.Lookup(new JsonObject { ["kind"] = "events", ["query"] = name }, Master, scan);
        Quest Made(string name, params QuestPart[] parts)
        {
            var quest = Quest.MakeRaw();
            (quest.name, quest.root, quest.description) = (name, DefDatabase<QuestScriptDef>.GetNamed("TradeRequest"), "A farmer lost 460 geese. " + new string('x', 122) + " and 123456789 more to find. The reward is a golden egg.");
            foreach (var part in parts) quest.AddPart(part);
            quest.SetInitiallyAccepted();
            manager.Add(quest);
            foreach (var part in parts.OfType<QuestPart_Counter>()) part.Start();
            return quest;
        }

        foreach (string name in (string[])["TradeRequest", "OpportunitySite_BanditCamp", "Hospitality_Refugee", "PawnLend", "AncientComplex_Standard", "Hack_Spacedrone", "ThreatReward_Raid_Joiner"])
        {
            if (DefDatabase<QuestScriptDef>.GetNamedSilentFail(name) is not { } def || def.IsRootRandomSelected && !def.CanRun(1000, Find.World)) continue;
            var quest = QuestUtility.GenerateQuestAndMakeAvailable(def, 1000);
            foreach (var rewards in quest.PartsListForReading.OfType<QuestPart_Choice>().Where(part => part.choices.Count > 1).ToList()) rewards.Choose(rewards.choices[0]);
            string offered = LineOf(quest);
            bool asks = quest.State == QuestState.NotYetAccepted;
            if (asks) quest.Accept(null);
            quest.acceptanceTick -= 2 * GenDate.TicksPerDay;
            yield return Ticks(300);
            string taken = LineOf(quest);
            if (quest.Historical) { Check(taken == "", $"{name} is over, so it is gone: {taken}"); continue; }
            Check(!asks || offered.Contains("(offered") && offered.Contains("left to accept") == quest.acceptanceExpireTick >= 0 && !offered.Contains("0 seconds"), $"an offer says how long it stands: {offered}");
            Check(taken.Contains(asks ? "(accepted 2 days ago)" : "(running for 2 days)") && taken.Contains(". About: ") && taken.Length < 600, $"{name}: {taken}");
            var guests = quest.QuestLookTargets.Select(target => target.Thing).OfType<Pawn>().ToList();
            if (name == "Hospitality_Refugee")
                Check(taken.Contains("Guests depart in") && taken.Contains(". People: ") && taken.Contains(Colony.Tag(guests[0])) && !offered.Contains('#') && !taken.Contains("Factions:"), "guests are named once they are there, and the timer of the quest tab is in it");
            if (name == "AncientComplex_Standard") Check(taken.Contains("0 / "), "what is done is in it");
            string whole = Asked(quest.name);
            Check(whole.Contains("active quest: " + Text.Clean(quest.name, 60)) && whole.Contains(Text.Clean(quest.description.Resolve(), 1200)[^20..]), $"a lookup has all of it: {whole.Length} characters");
            quest.End(QuestEndOutcome.Unknown, sendLetter: false, playSound: false);
            foreach (var guest in guests.Where(guest => guest is { Destroyed: false } && guest.Faction == Faction.OfPlayer || guest.Spawned)) guest.Destroy();
            Check(LineOf(quest) == "", "a quest that is over is not in it");
        }
        DestroyPawns(Map, pawn => pawn.HostileTo(Faction.OfPlayer));

        var (one, away, faction) = (OurPeople[0], Find.WorldPawns.AllPawnsAlive.First(pawn => pawn.RaceProps.Humanlike && !pawn.IsColonist), Colony.Factions.First());
        var secret = new QuestPart_Counter { done = "The guests will betray you" };
        var geese = Made("Goose Chase", new QuestPart_Counter(), new QuestPart_Counter { done = null, alert = "Foxes in 3 hours" }, secret,
            new QuestPart_LookTargets { targets = [one, away] }, new QuestPart_InvolvedFactions { factions = [faction] });
        secret.DebugForceComplete();
        string line = LineOf(geese);
        Check(HasAll(line, "Geese counted 3 / 7", "Foxes in 3 hours", "People: " + Colony.Tag(one), "Factions: " + faction.Name, "460 geese") && !line.Contains("golden egg"), "a quest of any mod works by itself: " + line);
        Check(!line.Contains("betray") && !line.Contains(Colony.Tag(away)), "what is not going on now, and who can't be seen, stays out");
        Check(line.EndsWith("x and..."), "a long description doesn't end inside a number: " + line[^30..]);
        Check(HasAll(Asked("goose"), "golden egg", "Bring Goose Bob") && !Asked("").Contains("active quest"), "the lookup has what the report leaves out");
        geese.root = null;
        Check(!LineOf(geese).Contains("Factions:"), "without a definition the game shows no factions, so neither does the report");
        geese.root = DefDatabase<QuestScriptDef>.GetNamed("TradeRequest");
        geese.hidden = true;
        Check(!Section().Contains("Goose Chase") && !Asked("goose").Contains("Goose Chase"), "a hidden quest is in neither");
        (geese.hidden, geese.dismissed) = (false, true);
        Check(!Section().Contains("Goose Chase"), "nor is one the player dismissed");
        geese.dismissed = false;

        var broken = Made("Broken Bridge", new QuestPart_Counter { done = "Stones 1 / 2" }, new QuestPart_Broken { done = "never read" });
        Check(HasAll(LineOf(broken), "Stones 1 / 2", "About: A farmer") && LineOf(geese) == line, $"a broken quest loses only what is broken, and the others nothing: {LineOf(broken)}");

        var body = PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate);
        SpawnNear(body, one.Position, 6);
        var (wake, unreadable) = (Made("Wake", new QuestPart_LookTargets { targets = [body] }), Made("Unreadable"));
        body.Kill(null);
        Check(LineOf(wake).Contains($"People: {Colony.Tag(body)} (dead)"), "who died is not taken for alive: " + LineOf(wake));
        body.Corpse?.Destroy();
        SetField("accepterPawn", unreadable, new UnreadablePawn());
        unreadable.initiallyAccepted = false;
        Check(LineOf(unreadable) == "" && LineOf(geese) == line, "a quest whose first line breaks doesn't take the others with it");
        manager.Remove(unreadable);
        (geese.acceptanceTick, geese.acceptanceExpireTick) = (-1, NowTick + GenDate.TicksPerHour);
        Check(LineOf(geese).Contains("(offered, 1 hours left to accept)"), "the last hours of an offer are not 0 days: " + LineOf(geese));

        string full = string.Concat(Enumerable.Repeat("wide ", 30));
        for (int i = 0; i < 40; i++) Made($"{i} {full}", new QuestPart_Counter { done = full }, new QuestPart_Counter { done = full }, new QuestPart_Counter { done = full }, new QuestPart_InvolvedFactions { factions = [.. Colony.Factions] }, new QuestPart_LookTargets { targets = [.. OurPeople] });
        int listed = Set.activeQuestsListed;
        Set.activeQuestsListed = 22;
        string many = Section();
        Set.activeQuestsListed = listed;
        Check(many.Length is > 2800 and < 3100 && many.Split('\n').Count(entry => entry.Contains(" (")) < 22 && many.Contains(" more not listed)"), $"many quests don't make the report longer: {many.Length} characters");
        foreach (var quest in manager.QuestsListForReading.ToList()) manager.Remove(quest);
    }
}
#endif
