# Contributing to Unwritten

Pull requests are welcome. [AGENTS.md](AGENTS.md) has the rules for every change, above all when to write [comments](AGENTS.md#comments) and what to [test](AGENTS.md#tests). What the mod does for players is in the [README](README.md).

## How it works

The AI never touches the game itself. It gets text and answers with JSON, and the mod checks everything before it happens. The one exception is the separate [custom events](README.md#custom-events-experimental-add-on) mod: there the AI writes code, which is checked and rehearsed first.

```
What happens in the colony          Recorder
        |
Report with a size limit            Briefing  <- Catalog (what can happen now)
        |
The AI, in the background           Conversation -> Programs or WebAi
        |  may look things up twice
Check                               Steps, World
        |  mistakes go back to the AI once
Schedule, saved with the colony     GameMaster
        |
Run each step on its own            Steps, World
```

A planned event is a list of steps. Choices, chances and conditions (`if`) hold their own steps:

```json
{
  "title": "The hungry stranger",
  "in_hours": 6,
  "why": "A small kindness to pay off later.",
  "steps": [
    { "do": "letter", "title": "A stranger at the gate", "text": "A thin man asks for food.",
      "choices": [
        { "label": "Feed him", "if_not": "The caravan he spoke of never came.", "steps": [
          { "do": "take_items", "name": "MealSimple", "amount": 5 },
          { "do": "delay", "hours": 48 },
          { "do": "event", "name": "TraderCaravanArrival" } ] },
        { "label": "Send him away", "if_not": "", "steps": [] } ] }
  ]
}
```

`if_not` is what the player reads if the promised event turns out to be impossible.

**The game's own dice.** Harmony hooks catch random rolls such as mental breaks. Each becomes a held roll that the AI can release, delay, change (mental breaks only) or drop. Weather is different: the AI plans it ahead. If a hook fails, the game rolls as usual.

**Memory.** The history (the last 5,000 entries) is saved with the colony. The report holds only recent days, a short chronicle and the AI's own notes, so it doesn't keep growing. The AI can look up the rest, and the whole file of any person.

| File in `src/` | Job |
|---|---|
| `GameMaster.cs` | When to plan, what is due, memory, the backup storyteller. Most of what is saved |
| `Rhythm.cs` | How often and how strong a storyteller's threats come: the reference for the AI |
| `Personality.cs`, `Portrait.cs`, `Attitude.cs` | The personalities (texts in `mod/Defs/Storyteller.xml`), what the storyteller should know, and how each feels about the colony |
| `Conversation.cs`, `Protocol.cs` | One planning talk, its rules, and the JSON schema of the answer |
| `Plot.cs` | The secret main plot, which only the AI reads |
| `Briefing.cs`, `ActiveQuests.cs`, `Character.cs`, `Defences.cs`, `Fights.cs` | The report and the lookups: quests, people, the colony's strength, past fights |
| `Catalog.cs` | Finds every event and quest, and which can happen now |
| `Steps.cs`, `World.cs`, `If.cs`, `Changes.cs`, `Feelings.cs`, `Theft.cs`, `Truces.cs`, `Conditions.cs` | The building blocks: a check and a run for each |
| `Arrivals.cs`, `EventFields.cs`, `Newcomers.cs`, `Choices.cs`, `LetterLinks.cs` | Their details: who comes, with which trader, animal or leader, who stays, what a choice costs, whom a letter leads to |
| `OtherMods.cs`, `Gossip.cs`, `AddOn.cs` | Other mods: making their code work with our storyteller, telling RimTalk and EchoColony the story, and where our add-on joins in |
| `AlliedHelp.cs` | Allies who help in a fight |
| `LetterCheck.cs` | The optional check of an event's texts, right before it comes |
| `Prayers.cs`, `Remarks.cs`, `Chapter.cs` | Speaking to the storyteller, its short remarks, and its chapters |
| `Rolls.cs` | Hooks into the game's dice |
| `Recorder.cs` | Writes down what happens, and puts the AI's words on letters |
| `Service.cs`, `Programs.cs`, `WebAi.cs`, `SignIn.cs`, `Costs.cs`, `Spent.cs` | The AI services: how to ask them, sign in, and what it costs |
| `Settings.cs`, `StoryTab.cs`, `StorytellerScreen.cs`, `Welcome.cs`, `ProblemReport.cs` | What the player sees |
| `Phrase.cs`, `Colony.cs`, `Text.cs` | Text in the player's language and in English for the AI, finding people and places by name, reading JSON safely |
| `WithoutMod.cs` | Saves everything of ours so that the game can load the colony without the mod |
| `SelfTest*.cs`, `RhythmTest.cs`, `Benchmark.cs`, `LongRun.cs`, `Autopilot.cs` | The tests in the game (debug builds only) |

| File in `custom-events/` | Job |
|---|---|
| `src/CustomEventsMod.cs` | Its settings, and how it joins Unwritten |
| `src/Workshop.cs` | From an idea to an event that runs. What is saved |
| `src/EventWriter.cs`, `src/EventProtocol.cs`, `src/EventReference.cs` | Having the code written: the talk, its rules, and what the game offers |
| `src/EventBuilder.cs`, `src/Allowed.cs`, `compiler/` | Compiling the code and checking what it may use |
| `src/Rehearsal.cs` | The hidden copy of the game |
| `src/StoryEvent.cs` | What the code builds on |
| `src/CustomTest.cs` | Its tests in the game (debug builds only) |

## Build

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), RimWorld 1.7, and Harmony from the Steam Workshop. The result goes to `mod/Assemblies`.

```
dotnet build src -c Release
```

For the custom events add-on, run these too. Always build both mods from the same download.

```
dotnet build custom-events/compiler -c Release
dotnet build custom-events/src -c Release
```

If RimWorld is not in Steam's default folder, add `"-p:RimWorldDir=D:\Games\RimWorld"`. If Harmony is not in the Workshop folder next to the game, add `"-p:HarmonyDir=D:\path\to\Harmony\1.7\Assemblies"`.

## Test

Which tests a change needs is in [AGENTS.md](AGENTS.md#tests).

| Command | What it does |
|---|---|
| `dotnet run --project tests` | Seconds, without the game: talking to AI services, reading answers, and what custom events may do. Build both mods first, and never run two at once from the same checkout |
| `./test.ps1` | About a minute, in the real game with a fake AI and its own save folder. Without the add-on |
| `./test.ps1 -Only Theft,Truces` | About 40 seconds: only the [parts](#parts-of-the-test-in-the-game) you name. Needs only Harmony |
| `./test.ps1 -Custom` | About five minutes: a custom event from idea to event, with real rehearsals. Then the colony without the add-on, without Unwritten, and with each again |
| `./test.ps1 -Languages` | About a minute: every window in every language, with screenshots, and which texts don't fit. `./test.ps1` does it too, without the screenshots |
| `./test.ps1 -Live` | A few days with the real Claude Code. Uses your plan. Add `-Service codex -Model gpt-6.2-sol` for another plan (`codex` or `antigravity`), also with `-Long` |
| `./test.ps1 -Long` | A developed colony plays 30 days by itself with the real Claude Code. Uses your plan. Add `-Fake` for a free run with a fake AI |
| `dotnet run --project tests -- ask claude haiku low report.txt` | Sends one saved report to a real service and prints the answer. `./test.ps1` leaves reports in `%TEMP%\unwritten-test\<your checkout>\test\fake\prompt-*.txt`. Set `UNWRITTEN_PERSONALITY` to a name such as `Unwritten_Martha` to ask as that storyteller, and `UNWRITTEN_KEY` to an API key |

The other switches, such as `-Bench`, `-Mods` and `-Compare`, are explained at the top of [`test.ps1`](test.ps1).

`./test.ps1` needs Harmony and [Leo - Events](https://steamcommunity.com/sharedfiles/filedetails/?id=3730168769) from the Steam Workshop, and takes `-RimWorldDir`. It links `Mods\Unwritten` and `Mods\UnwrittenCustomEvents` to your checkout for your own game, but leaves folders you copied there yourself alone. Up to three games run at once, from separate terminals, and they wait while you play yourself. If Windows blocks the script, use `powershell -ExecutionPolicy Bypass -File test.ps1`.

### Parts of the test in the game

A new part also goes into the list in `test.ps1`.

| You changed | `-Only` |
|---|---|
| A step the AI can use, camps, settlements, relations between factions | `EveryBlock` |
| Choices in letters, what the player pays, prisoners as a price | `RicherChoices` |
| Who comes and how: raids, visitors, allies | `WhoComes`, and `Truces` for truces |
| Details of an event: which trader, which animals | `EventFields` |
| People who join, prisoners and guests who arrive | `WhoStays` |
| Lasting changes to a person, opinions and moods | `LastingChanges`, `Feelings` |
| `if` and waiting for an answer, ending a condition, theft | `IfAndWait`, `EndingConditions`, `Theft` |
| Short remarks between plans | `ShortRemarks` |
| Links in letters | `LetterLinks` |
| What RimTalk and EchoColony hear of the story | `StoryForRimTalk`, also with `-WorkshopMods 2009463077,3551203752` |
| What the AI is told about people, fights, quests | `WhatTheAiKnows`, `FightRecords`, `QuestsInTheReport` |
| Plans, notes, the main plot and history, letters about weddings, births and losses, more than one colony | `PlansAndMemory`, `TwoColonies` |
| Prayers and rituals | `PrayersTest` |
| What the storyteller remembers of how the colony treats it | `Attitudes` |
| The fact check of a chapter, saving the book | `CheckedChapters` |
| The fact check of an event before it comes | `CheckedLetters` |
| What the storyteller should know | `WhatToKnow` |
| Pacing and the backup storyteller | `RhythmAndBackup` |
| AI services with a key or an address | `WebService` |
| Which AI is asked when the first one fails | `OtherAis`, and `SettingsTest` for its list in the settings |
| The problem report, and where to post it | `ReportWindow`, `WebService` |
| The limit box, model names and saving in the settings, the two free choices, signing in to OpenRouter, the Story tab with a storyteller that is not ours | `SettingsTest` |
| Finding and choosing AI programs on this computer | `LocalPrograms` |
| Events of other mods, errors while a report is made | `OddEvents`, `BrokenReports` |
| Texts and windows | `EveryLanguage` |
| Asking and correcting the AI, choosing another service and signing in to Claude Code, the welcome window, request limits, held rolls, the stand-in when the AI fails, writing a chapter, saving plans and memory | none: only the full `./test.ps1` tests these |

## Add something

**A building block** (something new the AI can do). There is no stable API for adding one from another mod, so add it here:
1. Add a line to `Blocks` in `Steps.cs` with a check and a run. The check calls `check.Fail(...)` with a message that tells the AI how to fix it. The run returns `Done`, `Later` (tried again every hour, for about half a day) or `Failed`.
2. Describe it under "Steps" in `Protocol.Rules`.
3. Add its name to the `do` list in `Protocol.Schema`, and any new field too.
4. If it can turn out to be impossible later, add it to the `if_not` line in `CheckList` and to the sentences about `if_not` in `Protocol.Rules`.
5. Test it in `EveryBlock` in `SelfTest.cs`.

**A dice roll:** add it to `Kinds` in `Rolls.cs`, with a Harmony patch that calls `Hold`. It needs a building block with the same name, which runs when the AI lets it happen.

**An AI service:** if it speaks OpenAI's chat completions, add one entry in `Service.cs` and the prices of its models in `Costs.cs`. A program on the player's computer also needs its arguments and an answer reader in `Programs.cs`.

**Something the AI should know:** add a `Part` in `Briefing.Write`. For details it can ask for, add a kind to `Briefing.Lookup` and to both halves of `Protocol.cs`.

## Rules to keep

- Never wait for the AI on the game thread.
- Never trust an answer: check every name, number and type. Read JSON with the `Json` helpers and pass outside text through `Text.Clean`.
- Check again when a step runs. The colony may have changed since the plan was made.
- One broken event or hook must never stop the others or the game.
- What the player reads is a `Phrase` with a text in `mod/Languages/English`. What the AI reads, what is saved and what is compared stays English.
- Hard-code no events, so other mods' events keep working.
- Rules and schema together must stay under 31,000 characters, with every quotation mark counted twice, or they don't fit on a Windows command line. The offline tests check it.
- Don't use the game's own event queue (`incidentQueue`). An event that throws there is never removed, and stops the storyteller at every tick. `GameMaster` has its own schedule.
- A colony must load without the mod. For anything new in a save, follow `WithoutMod.cs` and add it to `LeaveBehind` in `SelfTestRemoval.cs`.
- Mark a line in the history as `told` only if the player saw it. Chapters and RimTalk use those lines, and must give no secrets away.
- Never read or store the login of a plan, and never add a button that signs in to Claude. Anthropic doesn't let other programs offer that.

## Make your mod work with Unwritten

Mostly, you do nothing. The AI picks from what is loaded:

- **Events:** any `IncidentDef` with a base chance above 0, that another storyteller lists, that is a disease, or that has its own timing per biome (`mtbDaysByBiome`). Others are left out, because their mod normally starts them. For something soon, `CanFireNow` must say yes. The AI sees the name, label, mod, whether it is a threat or a disease, and the first 90 characters of `letterText`, so make those say what it does.
- **Who comes:** if your worker builds on `IncidentWorker_RaidEnemy`, `IncidentWorker_RaidFriendly` or `IncidentWorker_NeutralGroup`, the AI can choose the faction, after asking your `FactionCanBeGroupSource`. If your code sets `parms.faction` itself, the AI can't choose.
- **Quests:** any `QuestScriptDef` the game may pick at random, or that is epic.
- **Weather and illnesses** are listed too, and the AI can look up **items**. It mostly hears of your **mental breaks and inspirations** only when the game rolls one.
- **Incidents your mod starts itself** always go ahead, except a raid on the colony by a faction that has agreed to a truce. If they run through `IncidentWorker.TryExecute` or send a letter, the AI is told and plans around them.

## Add a storyteller

A personality is plain text in a `StorytellerDef`, so you need no code. Copy one from [`Storyteller.xml`](mod/Defs/Storyteller.xml), with `ParentName="UnwrittenStoryteller"`, and make your mod load after Unwritten. Change the `defName`, name, description, both portraits and the text (up to 1,500 characters). Say what the storyteller sends, how it leans on threats, what it does with a struggling and a thriving colony, what it loves and resents in people, and how it sounds. Change or delete `animal` too, the picture in the Story tab: eight steps of a run for while the AI works, then lying down for while it has nothing to do, side by side and 1152 x 96 in all. Without it, only the dots after the title move while the AI plans.

## Translate the mod

You only need a text editor. The texts are in `mod/Languages`, one folder per language, named like the game's own (`German`, `Italian`, `Turkish`).

- **To correct one:** change the text in `Keyed/Unwritten.xml`, or in `DefInjected` for the storytellers and a few others. The comment above each text is the English it was made from.
- **To add one:** copy the folder of a language you know, name it after yours, and translate the texts. Leave the comments as they are.

Keep `{0}`, `{1}` and `\n`: the mod fills in names and numbers there. It can't change their endings, so "Requests used: {0}" is easier than "{0} requests used". Restart the game to see your work.

`dotnet run --project tests` finds missing texts, lost placeholders and English that has changed since. `./test.ps1 -Languages` says which texts don't fit. Then open a pull request, or put the files into an [issue](https://github.com/Sy101/unwritten/issues).

## Publish

1. Raise `modVersion` in both `About.xml` files, to the same number, and merge that to main.
2. Run the full `./test.ps1`. The release script doesn't.
3. Run `./release.ps1 -Publish`. It builds both mods from the newest main, runs the offline tests, and puts a zip of each on GitHub. Without `-Publish` it uploads nothing. Do this for every version that goes to Steam, because Steam keeps no older ones.

- **Always publish both mods from the same build,** even when only one changed. The add-on stays off with any other build of Unwritten.
- **Before the first upload to Steam,** ask Anthropic whether starting the player's own Claude Code is allowed. Its [rules](https://code.claude.com/docs/en/legal-and-compliance) leave that unclear.
- **Keep the add-on off the Workshop for now.** It compiles code and starts a hidden game, which can look like malware.
- **After the first upload, never rename** the `packageId`, the namespace, def names, the class `UnwrittenMod` or the mod's folders in the save data and config. Players would lose their colonies, settings or files.
- **After a new name or picture,** run `design/render.ps1`. It draws the Workshop preview, the mod icon and the storytellers' animals, which are in `design/animals.html`.
