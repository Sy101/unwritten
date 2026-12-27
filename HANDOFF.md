# Unwritten: AI Storyteller, handoff

**Goal:** a RimWorld 1.7 mod where an LLM is the storyteller (game master), running on the player's own AI subscription, or on an open model on their own computer.

**Status (24 December 2026):** The AI runs the whole story in the game, and the player chooses which AI. Three separate attempts were built and compared (pull requests 4, 5 and 6). This is the combined version: attempt A with the best parts of B and C. Not proven yet: long games and balance.

## What we found

### RimWorld 1.7
- It replaced Unity with Ludeon's own engine, Waylith, on .NET 10. Many older modding guides are out of date.
- Mods target `net10.0` and reference `Assembly-CSharp.dll`, `UnityStubs.dll` and `Waylith.dll`. Building needs the .NET 10 **SDK**, not just the runtime.
- Harmony 3 is needed to catch the game's own dice rolls. Without it the whole mod stays off (`LoadFolders.xml`).
- A storyteller is a `StorytellerDef` (XML) with a list of components. A custom `StorytellerComp` overrides `MakeIntervalIncidents` and returns `FiringIncident`s. Check `incident.Worker.CanFireNow(parms)` first.

### RimAgent, for inspiration only
[Source](https://github.com/RedstonePanda00/RimAgentOrca), MIT licence, read at commit `f380162`. We read the main parts, not all 35,000 lines, and did not run it.

- Every 4.8 in-game days, starting on day 5, the AI plans a batch of events. The mod validates and schedules them.
- Built-in AI needs an API key (DeepSeek, OpenAI, Gemini or OpenAI-compatible).
- Claude Code or Codex can connect over MCP and plan events without an API key.

Gaps our mod should avoid:
1. **The agent must stay open.** The mod can't wake it, so it has to keep polling, which could use a lot of the player's plan.
2. **The AI isn't fully in charge.** The storyteller XML also runs the normal raid, disease, trader and quest generators.
3. **Limited choices.** It uses existing events only, with strength limited to 0.75-1.25x.

### Running on a Claude plan
One small test decision each on Haiku and Sonnet took about 3 seconds through headless Claude Code. A real colony summary will be larger. Flags used:

```
claude -p --model haiku --effort low --safe-mode --tools "" --strict-mcp-config --no-session-persistence --system-prompt "<storyteller rules>" --input-format stream-json --output-format stream-json --verbose --json-schema "<schema>"
```

The report goes in as one JSON line on the input. The answer is in the `structured_output` field of the line with `"type":"result"`.

### Other AI services
Checked on 24 December 2026, the ChatGPT and Google plans again on 26 December. The list is in `Service.cs`.

| Route | How | Tested |
|---|---|---|
| Claude plan | Claude Code | Real plans in the game |
| Claude Code with a key or cloud service | Claude Code | Only the sign-in check. No real plan yet, because that needs a key |
| ChatGPT plan | Codex (`codex exec`), 0.180 | Real plans in the game with all four models at low effort (`-Long -Seed 7`, 3 to 6 days, and a new colony with `gpt-6.2-sol`): 23 plans in 23 requests, 5 to 10 s each |
| Google AI plan | Antigravity (`agy`), 1.6.4 | Real plans in the game with all four models at low effort (`-Long -Seed 7`, 1.5 to 4 days): 14 plans in 16 requests, two of them lookups, 8 to 20 s each |
| Open model on this computer | Ollama or LM Studio, over their OpenAI-style web API | Real plans with Ollama and `qwen3:8b`, outside the game: 16 s on an RTX 5070 Ti. LM Studio not tested |
| API key: OpenAI, Qwen, Mistral, DeepSeek, OpenRouter | The same web API | Addresses and error messages only. No real plan yet, because that needs keys |

- **Only the plan:** a key in the environment comes before the plan's login, without a word. For Claude Code that is everything named `ANTHROPIC_...` or `CLAUDE_CODE_USE_...`, for Codex `CODEX_API_KEY` and the `OPENAI_...` workload identity (0.180 ignores `OPENAI_API_KEY` and `OPENAI_BASE_URL`). `Programs.Run` removes them. `CLAUDE_CODE_OAUTH_TOKEN` and `CODEX_ACCESS_TOKEN` are plan logins and stay.
- **Claude Code with a key** (`claude-key`) is a service of its own. Anthropic doesn't want products that run Claude Code to restrict its sign-in methods, and nobody with a plan should pay for a key by accident. There nothing is removed, the settings files count, and a plan login is refused.
- **Risk warning:** every plan has one (`Service.Risk`), based on the company's terms on 26 December 2026. The player reads it before the plan is chosen (`UnwrittenMod.PickService`), and it stays in the settings. How sending works comes first, and the text says no more than what we found, without the age limits (decided on 26 December 2026). No warning for keys and local models.
- **Ask me before each request** (`askFirst`): on with a plan, otherwise off, until the player decides (`Settings.AskFirst`). The player sends each request with a click, so that it is not automated. That this makes it allowed is hearsay, not something a company wrote, so the texts don't claim it. The click for a new plan comes before the report is written, so the report is fresh. Lookups, corrections and custom events need one each. A lookup or correction waits half a day of the game at most, and what waits is dropped when the player chooses another service, so a click never reaches the old one. A talk that waits for a click doesn't count as the AI being in charge.
  Its letter is only among the game's letters while they are drawn (`SendLetterHook`), never in the archive or the save. Other mods read both for what happened in the colony, and RimTalk's colonists would talk about it.
- **Who is asking:** `CLAUDE_CODE_ENTRYPOINT` and `CODEX_INTERNAL_ORIGINATOR_OVERRIDE` name the mod, as T3 Code does with its own name. Both are undocumented.
- **Claude Code's settings files** can hold a key or another address too, and `claude auth status` doesn't show the address, so on the plan both calls get `--setting-sources ""`. A proxy that is set only in those files is then ignored as well. An administrator's settings still count.
- **Sign-in check:** before each request and for the connection test, `claude auth status` (JSON), `codex login status` (on the error output) or `agy login --status`. It costs no request. `codex login status` never mentions `CODEX_API_KEY`.
- **Setting up:** the welcome window and the **AI** page lead there. Until the player chooses something (`Settings.Untouched`), no AI is asked. Only a local model at the usual address of Ollama or LM Studio is chosen for them (`Service.OnThisComputer`), never a plan or a key (decided on 26 December 2026).
- **Signing in** is a command the player pastes into a terminal (`Programs.SignInCommand`), never a button of ours, because Anthropic doesn't let others offer Claude login. It has the whole path, because Claude Code's installer doesn't always put its folder on the PATH.
- **Pages to get a program or a key** are in `Service.Page`, checked on 25 December 2026. The key pages are behind a login, so we only know them from each service's documentation.
- **Trying again:** what cost no request (no program, no key, signed out) is tried again every 4 hours of the game, real failures wait longer each time. Closing the settings tries at once, because the game then calls `Mod.WriteSettings`.
- **Codex** has no single switch for "no tools", so we turn off each one. It stops at a switch it doesn't know, so a very old Codex has to be updated. There is no safe switch for `exec` (JavaScript without disk or network), `wait` and two tools for messages to the user (0.180), nor for the player's own `AGENTS.md`, so the rules tell it to ignore that file.
- **The computer's user name** is in the path of the folder the programs run in. Codex is told not to send that. For Claude Code only the undocumented `CLAUDE_CODE_DISABLE_ENVIRONMENT_INFO=1` stops it (2.1.358, checked with a local server), so an update could bring it back without a word.
- **Antigravity** has no place for rules, so they go in front of the report. The reasoning level is part of the model name. Signed out, it opens the browser at every try, so the sign-in check matters most there. Whether a key can replace its plan is not known. Google's [terms](https://antigravity.google/terms/) allow headless use of the unmodified program, but not as a "raw model proxy", and what we do is close to that. Users [report suspensions](https://discuss.ai.google.dev/t/212134) after similar use, but it stays, with a warning (decided on 25 December 2026). Google says a suspension is for Antigravity only, not the whole account. T3 Code uses `agy acp` instead, which Google's forum support [called permitted](https://discuss.ai.google.dev/t/192027). The older Gemini CLI is left out: its terms call this a violation.
- **Local models:** Ollama lets a model read only 4,000 tokens on graphics cards under 24 GB, and silently drops the rest, rules included. The mod notices and says so. `qwen3:8b` makes more mistakes than the big models, such as an event without a name. More than ten open models were compared on two saved colonies, with plans judged blind out of 25: Claude Sonnet about 23, the full Muse Glimmer 1.5 30B 17.5 (207 s and more on 16 GB), its 3-bit GSQ-RCO version 16.3 (26 to 32 s, 0.4 false statements in a plan), the 2-bit one 15.0 (0.9 false), Bonsai 2 27B 13.0, `gemma4:12b` 9.3. So the README recommends the 3-bit one. It also ran a colony for six days: 8 plans, none failed. Not tried: LM Studio, and a real 12 GB card.
- **Fewer mistakes of small models:** only local models get the most important facts again at the end of the report (`Briefing.Reminder`), and have to give the player choices with an effect. For every model, an event that is already planned is left out together with its letter (with a correction if more hangs on it), and free medicine is refused when there is plenty, unless it has a catch. Measured together, blind, shortly before the letter and the catch were added, on two saved colonies with one prayer for medicine, 5 to 12 plans each, mistakes in a plan before and after: `gemma4:12b` 2.2 and 0.4, Bonsai 2 27B 2.4 and 0.6, Gemma 4 E4B 2.8 and 1.8, the 3-bit Muse 0.2 both times. `gemma4:12b` took 78 s instead of 64, the others about as long as before. Tried without gain: an enforced JSON schema (made Muse worse), a second round in which the model checks itself, the whole report twice, and temperature 0.4 (`gemma4:12b` never stopped thinking).
- **More varied events:** the rules ask for the least expected idea that fits, and only local models get a few random suggestions in the report (`Briefing.Dice`). **Look for unusual events** in the settings switches both off, `-Long -Ordinary` does it for a test. Tried on four saved colonies without a prayer, at low effort, and judged blind (27 December 2026). Sonnet with the old rules sent traders, visitors or a joiner in 18 of 19 events; the new rule raised how fresh its plans are from 1.4 to 4.0 out of 5 and how well they fit from 3.9 to 4.8 (16 and 8 plans), but doubles its requests and time, because it looks people up first. Dice on top gave 3.6 and 4.2 (10 plans). The small Muse ignores the rule (2.0 instead of 1.9), but with both it gets 2.9, and two plans for the same moment tell the same story in 2 of 20 pairs instead of 16 (10 plans each). Less gain, or none: removing 'A normal event is one "event" step', asking for several steps, for a reason and a detail, or listing the events sent lately, two example events, and medium effort. Not tried: ChatGPT, Gemini, and whole runs over many days.
- **Web API:** models differ in which reasoning levels they accept. If one refuses, the mod asks again without the extras.
- **No Gemini key** (removed on 26 December 2026): Google's [terms](https://ai.google.dev/gemini-api/terms) say the API is not for consumer use, not for apps that people under 18 are likely to use, and only for paid keys in the EEA, Switzerland and the UK. OpenRouter still has Google's models, under its own terms, which we have not checked for this.
- **Alibaba's Coding Plan** forbids use outside coding tools, so it is not offered.
- **API keys** are kept as plain text in the mod's settings file, never in a save or a log.

## Approach

We write our own mod from scratch. RimAgent is only a source of ideas: we don't copy or build on its code.

### What the game already gives us
Checked in the 1.7.5041 game code.

- **The AI can be in charge.** The usual raids, diseases and traders only run if a storyteller lists them, so ours doesn't. We inherit `BaseStoryteller`, but `<comps Inherit="False">` replaces its components, so what we want to keep of them is listed again ([below](#who-controls-what)). Active quests can also trigger their own events.
- **Regular checks.** The game calls each component every 1,000 ticks, 60 times per in-game day.
- **Don't use the game's event queue.** If an event in `Find.Storyteller.incidentQueue` throws, it is never removed: it throws again every tick and stops the rest of `StorytellerTick`. So `GameMaster` has a small scheduler of its own, which runs each event in its own try/catch.
- **`CanFireNow` is cached per tick.** It ignores the parameters on a second call in the same tick, so checking one event for two targets can give a wrong answer. Spread checks over ticks and catch errors from modded events.
- **Events that say yes and do nothing.** `IncidentWorker.TryExecute` returns true without running if the event has `requireColonistsPresent` (traders, visitors, refugee pods and more) and no free colonist is on the map. We ask that ourselves first (`Catalog.NobodyThere`), so such an event waits, and is not written down as if it had happened.
- **AI-written letters.** `IncidentParms.customLetterText` only works on some events, and others show its `{BASETEXT}` mark to the player. So we put the AI's words on the first letter that arrives while the event runs (`Recorder.cs`). An ambush on a caravan goes on in a later step (`LongEventHandler`), so its words and the rest of its steps wait for that.
- **Where a letter leads.** A letter step leads to the first person whose number it gives, if the player can see them now, and shows the first faction it names. The AI isn't told, because it can't get it wrong. With choices, the jump is missing when the time is up: it closes the window, and the game would throw the letter away unanswered.
- **Other mods are never named in the code.** `OtherMods.cs` and `Recorder.cs` go by what a mod's content and code do:
  - An event is in the AI's list as long as its mod gives it a chance, asked at every plan. One that would bring just any quest is left out, because the AI picks quests by name.
  - An event counts as happened only if something is new: the game numbers all things, letters, conditions and quests, and `Traces` compares the numbers. If all it did is open a window that stops the game, the AI's words, the rest of its steps and other plans wait for the player's answer.
  - An event of the AI or the backup storyteller that logs or throws an error failed if the player could notice nothing new (`Seen`). An error alone doesn't count, because many mods log some in events that work. One that threw isn't offered again until the game is restarted.
  - A quest that breaks while it is made is refused at `QuestManager.Add`, because the game starts it half-built. A broken one that a mod started by itself stays, but `Quest.IncreasesPopulation` no longer throws for it (`PopulationHook`), which would stop every other quest.
  - The game's dev tools and many mods look for an `OnOffCycle` or `RandomMain` part in the storyteller, to ask how strong a raid should be. Ours has `StorytellerComp_Silent` for them, which never starts anything.
  - Mods that work out the strength themselves call `DefaultThreatPointsNow` or override `ResolveRaidPoints`. While an event of the AI runs, the first is scaled and the second is limited to what the AI chose.
  - A storyteller's special rules are code that reads `Storyteller.def`. In the assemblies that a storyteller of a mod brings along, these reads give the backup storyteller while ours is active (`SeeBackup`). The rest of the game, and every other mod, still sees ours.
  - Kinds of passion are described with the game's own `GetLabel` and `GetLearningFactor`, which a mod has to change anyway to show its own.
- **Raid strength has a floor.** Below `StorytellerUtility.GlobalPointsMin()` a raid can't pay for one raider and silently fails, which hits young colonies.
- **A faction that is set is not checked.** With `IncidentParms.faction` filled in, `CanFireNow` skips the game's own test of who can come. A raid by someone who isn't hostile then silently becomes somebody else's, and one with fewer points than the faction needs logs an error. So we ask `FactionCanBeGroupSource`, the least points and the raid strategies ourselves (`Arrivals.cs`).
- **Many events ignore the faction:** orbital traders, everything that meets caravans, the tribute collector, shamblers and the ritual siege. There is no flag for it. `Catalog.TakesFaction` reads the worker's code: it must build on the game's raids or neutral groups, and no class on top of them may write `parms.faction`.
- **Reacting to disasters.** Components receive `Notify_PawnEvent`, for example when a colonist is hurt or lost.
- **Fallback.** `Storyteller.MakeIncidentsForInterval(comp, targets)` is public, so `StandIn` in `GameMaster.cs` runs the backup storyteller's components with it when the AI is unavailable.

Components don't save their own data, so our memory of the story belongs in a `GameComponent`.

### Structure
All C#, inside the mod, with no helper program. The [README](README.md#how-it-works) says what each file does.

### Rules the checker enforces
- What comes within a day must be possible now. Later steps and consequences of a choice only need to exist. Only what lasts counts: somebody who is asleep or downed may be up again by then.
- Goodwill is the exception: within a day it must be able to change, also inside a choice, because the player may pay for it.
- Big threats keep their distance, delays counted. What the player chooses themselves is exempt. This is asked again when a planned one is due, because the backup storyteller, a quest or a mod may have sent one since. It then waits up to half a day (a custom event two days) and is dropped after that.
- Settlement changes do the same: 3 days apart. A settlement stays if it is its faction's last one, if a quest, a trade request, pods or a player's caravan on their way need it, or if it has a map open. No new one closer than 7 tiles, or with 12 already within 27 tiles. At most 3 camps within 27 tiles. This holds for later steps too, and is asked again when the step runs.
- A faction the AI names for an event must be able to come: checked for what comes within a day, and again when it runs. A later one, or one whose goodwill an earlier step changes, may still change sides. If it can't come in the end, nobody comes in its place, because the letter names it. A raid gets the least points the faction needs, up to the strongest event allowed.
- Somebody new comes only while the game itself wants the colony to grow (`PopulationIntent`), because a person is worth more than any gift limit would allow. The game's own wanderers follow the same number. The colony's own lost people may return regardless, but not in the first 3 days, or losing them would mean nothing.
- A new person gets their skill and trait after the game has made them. As part of the request, the game would log errors when nobody fits, and give a trait with degrees the wrong one. They have no relatives here, because the game would invent some for the colonists.
- How a raid attacks (`tactic`, `arrival`) can be chosen only together with a faction, from what the game would allow that faction with those points.
- A truce is the only promise of peace the mod keeps, because the AI sold peace and then nothing held it. With one enemy in the world it would mean no raids at all, so it lasts 5 days at most, only one runs at a time, and the same faction pauses for 3 days after it. It covers raids on a home of the player, not caravans or quests the player accepted. It waits while fighters of that faction are on any map, or the running fight would break it at once.
- An attack that breaks a truce is recognised by the reason `AttackedSettlement` in `TryAffectGoodwillWith`. The game passes it for settlements and camps, also when they were hostile already. `AffectRelationsOnAttacked` would miss pods that land in a camp.
- `trader`, `animal` and `leader` on an event (`EventFields.cs`) are all or nothing: if the wish is no longer possible, the step waits and then fails like a missing faction, because the AI's words name it. Trader kinds are asked with the game's own tests (`TraderKindCommonality`, `CanSpawn`), which it skips for a kind it is given. An animal has no amount, because `pawnCount` would replace the strength.
- A leader is added to the group in `PawnGroupMakerUtility.GeneratePawns`, only during our event, and never replaces anybody, because sappers and breachers need certain people. Their power is taken off the points, and a raid that can't afford that is refused. A mod's raid may make its people elsewhere: then the leader stays home and the AI's words are dropped. If the event breaks, the leader goes back to the world.
- A mood step with a second person changes an opinion. Up to 20, because the game calls people friends or rivals from 20 on: one step can be the last push, but rarely makes a rival alone. Only the last 3 of these count between the same two people, so at most 60. The game's own limit would count each reason on its own.
- The last choice of a letter is always free. Its window can't be put off forever, so a colony with nothing would be stuck.
- What is paid in a choice makes room for a bigger gift in that same choice, or a fair sale would be refused. Goods count as what lies in store is worth, and weapons for a fifth, as with the game's traders. A prisoner counts as a flat 300 silver, far less than a slaver pays, or every captured raider would buy a fortune.
- A prisoner as the price (`hand_over`) is let go with the game's own release, which also brings the goodwill once they are off the map. If they are gone, the whole choice goes, never just the price. If they can't walk away, have joined the colony or are part of a quest, it can't be picked.
- When someone dies, is taken, sold, released, banished or sent to another faction in a pod, runs wild, turns on the colony, escapes or leaves for good, plans and open letters about them are withdrawn. A caravan, a pod in flight or a loan to a faction is not for good. A number decides who a text is about. Without one the name is enough, unless it is also a word of the game's own interface, such as Will. Parts that don't name them stay, but a choice that names them or has no effect left goes, and so does a letter left with fewer than two choices or no free last one.

### Difficulty and rhythm
Decided: no difficulty setting of our own. There was one (Harshness), and it counted on top of the game's. A personality ([below](#personalities)) leans within these limits and never moves them.

- **Strength** comes from the game's difficulty. `StorytellerUtility.DefaultThreatPointsNow` already contains its `threatScale`, so strength 1 is what the game itself would send.
- **Rhythm** comes from the backup storyteller, read from its def and not from its name, so storytellers of other mods work. `Rhythm.cs` knows the timers `OnOffCycle`, `RandomMain`, `CategoryMTB` and `SingleMTB` that count for the player's home. A mod's own class with the same fields as `OnOffCycle` or `RandomMain` is read like it, but only if the storyteller has none of the game's timers for that size of threat. Without any of these for big threats, Cassandra's are used and the report says so.
- **Hard limits** are few: the first big threat (`minDaysPassed`), the least gap (`minSpacingDays`, or `offDays` if there is at most one per cycle, never under a day) and the strongest event (1.3, or the top of `randomPointsFactorRange`). The rest is a reference that the AI may leave for the story.
- **The gap also depends on the difficulty:** 3 days divided by `threatScale`, between 1 and 6, or the backup storyteller's own if that is longer. With Randy's single day, a fake AI that always attacked nearly wiped out a colony in 12 days.
- **Randy's average** is one big threat every 7.1 days. His weights alone would give 8.9, but after 13 days without one (`maxThreatBigIntervalDays`) his next event is always a big threat. A simulation gave the same.
- **The choice** is on the game's storyteller screen, below our description. The game creates the colony's `Game`, with its components, before that screen opens, so the choice goes straight into `GameMaster` and is saved with the colony. The last one is kept in the mod settings as the default. A mod that replaces that screen hides the choice, and the default counts.
- **Without the mod** the colony goes on with it: the save names the backup storyteller as the game's own, and ours in a node beside it (`SavedStoryteller` in `GameMaster.cs`), which only the mod reads. Tried on 25 December 2026 with saves full of our letters, plans and moods: without the mod they load, play 3 days with events, and after saving again nothing of ours is left. Before this, the storyteller was empty and every tick gave errors.
- **Past threats:** the game keeps only the last big threat of each map, and none for caravans. `GameMaster` keeps the last 50, whoever sent them and wherever they were, and all of them count for the gap.
- **No stacking:** after a big threat of the AI, the backup storyteller's are skipped until the gap is over. Its own may come as close to each other as it likes.

### Personalities
Decided: each personality is a storyteller of its own on the game's screen. The game then shows, chooses and saves it, and another mod can add one in XML alone.

- **What makes one of ours** is the extension `Personality` on the `StorytellerDef` (`Catalog.IsOurs`). All share the parent `UnwrittenStoryteller` with its components. `Catalog.Ours` is only the plain one, whose personality the player can write. That text is saved with the colony, and the last one is the default for the next.
- **Its portrait** can be the player's too (`Portrait.cs`). The file window is the engine's own (`Waylith.Windowing`), so it works on every system. A copy cut to 580 x 620 goes to `UnwrittenPortraits` in the save data folder, named after its content. The colony saves that name, and without a file, it is the muffalo. The left edge of the large one is faded out, because the game writes its text over it. The engine reads only PNG and JPG, and ignores the rotation a phone notes in a photo.
- **Only text for the AI,** under "WHO YOU ARE" in the rules (`Protocol.RulesFor`). What holds for everybody stays in the rules: a way out, never destroying the colony, the limits. What was a matter of taste there ("fair, not kind", the dry narrator) is now the balanced personality (`Protocol.Balanced`).
- **They want different things** instead of being five steps of difficulty: feel at home, a tale, a laugh, a worthy opponent, suffering. Each text says the same things: what it sends, how it leans on threats in numbers, a struggling and a thriving colony, held rolls, voice.
- **Letters** take on the voice but never say "I", because the storyteller isn't part of the world. The one exception is its answer to somebody who [spoke to it](#speaking-to-the-storyteller). In the reasons under **Story** it speaks for itself. The writer of custom events gets the personality only for the voice of the letters.
- **After a switch** the plans and notes of the one before stay, and the new one is told to drop what doesn't suit it. It plans soon after the switch, at the earliest 6 hours after the last plan.
- **The backup storyteller** has no personality.

### Speaking to the storyteller
Decided on 25 December 2026: inside the story it is a higher being the colony can turn to. Writing to it as a player breaks the immersion, so that is a setting and off by default.

- **A prayer:** a button on a colonist, once a day. With Ideology only on the leader and the moral guides, unless the player lets everyone. Without Ideology nobody has such a role, so everyone can. The answer comes with the next plan, so it costs no request.
- **A ritual** that went well, also from other mods, brings a letter that opens the same window (a hook on `RitualOutcomeEffectWorker_FromQuality.GetOutcome`; trials and rituals without an outcome don't pass there). The next plan then comes earlier, at most one every 6 hours.
- **Writing directly:** the page **Talk** in the Story tab. Each message is a request with the whole report, and makes a plan like any other. It never shares an answer with a prayer, and stays out of the colony's history.
- **What the AI gets:** what was said is in its report under SPOKEN TO YOU, between « and ». The rules for answering and the field `answer` are only sent then (`Protocol.AnswerRules`, `WithAnswer`). The answer is checked as a letter step, so a deal follows the same rules as any letter with choices.
- **Not a wishing well:** the player's words are a wish and never an order, and the limits hold. The storyteller owes nothing and gives nothing for free, unless its personality is generous or the need is dire. In the first version Jasper sent ten gold as a joke when asked for ten thousand, and that was too accommodating.
- **It can ignore them:** `ignore` in the answer. The player then gets a letter that says only that, or "(ignored you)" under **Talk**. An answer that stays broken after the correction looks the same.
- **Tried and left out:** a shrine for offerings, because a deal can be made in a prayer. It is in the history of the pull request.
- **Known limits:** apart from a truce, a promise only lives in the AI's notes, nothing enforces it.

### More than one colony
- The main colony is the one with the most colonists, so it can change at any time. A plan, a letter and what comes of them keep the id of the colony they were made for (`Colony.HomeOf`). "home" in a step means that colony.
- If that colony is gone, the main one takes over. A gravship destroys the map it leaves, also the last one, so there may be no map at all during the flight. With a grav anchor the old map stays. If it is still a home of the player, plans and prices stay there, even with nobody on it.

### Settings
Three pages: **AI** (which one, how often), **Story** (what the AI decides) and **Advanced** (fine-tuning). Each fits without scrolling, and the test checks that. Only Advanced scrolls a little while custom events are switched on. New settings go on the page that fits, with a grey line below only if the player needs it to choose. Everything else is a tooltip.

- **AI service and model:** a list of models for each service. Under Advanced any other name can be typed. All ten of Claude Code were tried on 24 December 2026 (Claude Code 2.1.358).
- **Plan limits:** bars below the model, asked once each time the settings open. The programs say it themselves, without a request (`Programs.PlanLimits`): Claude Code through the control request `get_usage` (experimental, tried with 2.1.358), Codex through `codex app-server` (tried with 0.180.0), with the provider and addresses fixed because it reads the player's settings file. A limit for one model only shows while that model is used for something. Antigravity has `agy usage --json`, but its fields are not documented and we could not try it.
- **Request limit:** a number per real hour, day or week, counted back from now. What is typed counts once the player clicks elsewhere, presses Enter or closes the settings, not at every key.
- **Saving:** `Settings.Write` hides the game's own, which empties the file first. It writes a new file next to the old one and then swaps them. If that fails, a line in the log says so and the game goes on.
- **Which model does what (advanced):** every request belongs to a job: planning (with its lookups, and the chapters) or correcting a plan, and with the add-on also writing a custom event or fixing one. Each has a model and a reasoning level (`Settings.Planning`, `Correcting`, `CustomEventsSettings.Writing`, `Repairing`). Left alone, correcting follows planning and fixing follows writing. All use the same service. Changing the service clears the models.
- **Reasoning level (advanced):** `--effort`. Each level has its own time limit, and code gets at least 400 seconds. One plan took 8 s (Sonnet, low), 22 s (Sonnet, high), 64 s (Sonnet, max) and 203 s (Opus, max). At full game speed that can be more than a day, so events are timed from when the answer arrives.
- **Report size (advanced):** the most people, factions, settlements nearby, active quests, days of recent events, events and new quests the report lists. The size limit of each part grows with its setting. With everything at the maximum the report stays under about 100,000 characters.

### Problem report
The button **Copy problem report** in the Story tab (`ProblemReport.cs`). It is always there, on every page, and the alert "AI storyteller away" leads to it.

- **What is in it:** the state of the mod, the last decisions, the mod's own lines from the game's log, and the last request with its answer. A lookup or correction repeats the whole talk, so one request is enough. The rules are left out: they are the same for everybody with this version, except for the personality and what the add-on adds. An answer that could not be read is in it word for word (`heard` in `Programs.Ask` and `WebAi.Ask`).
- **The one that failed stays,** next to the last one: the mod tries again by itself, and that would push it out before the player looks.
- **Private:** everything goes through `Text.WithoutPrivate` before it is cut to length: the saved keys, keys and tokens from the environment, whatever looks like one, mail addresses, the user name, and any name in a path under `Users` or `home`.
- **60,000 characters at most,** cut in the middle of a part, because GitHub takes 65,536 in an issue. It is written as a code block, or every #12 would become a link there.
- Requests are only kept in memory. After a restart, only the state, the decisions and the log are left.

### Who controls what
Decided: the AI controls everything that can happen, unless a mod or quest forces an event at that moment.

- **Storyteller events and new quests:** only the AI starts them. Our storyteller inherits `BaseStoryteller`, but has its own list of components (`Storyteller.xml`): the game endings, one-time story quests and direct consequences: drilling infestations, wastepack infestations and noxious haze from pollution. Its randomly timed components (work sites, epic quests, beggars, pilgrims, Gauranlen pods, Polux trees) are left out, so the AI decides those too.
- **Exceptions that come by themselves,** as with every storyteller of the game, also while the AI is in charge. The backup storyteller skips them, so nothing comes twice:
  - the raids while the ship starts up. The AI can plan no big threat for that time, as the game's storytellers send no others either. One that was planned before is skipped. These raids count as past threats, so the AI knows of them,
  - the man in black, when no colonist is left standing. The AI can't send him, because he comes at most every 60 days,
  - allies who help in a fight (`AlliedHelp.cs`). The AI can send them too. The game's component picks its moments all over the year, which meets only a few percent of the fights. Ours throws its dice every 1,000 ticks of high danger, at most once every 2 days. In nine raids timed in the game that means help in about half of them: 10 to 30 percent of the quick ones, most of the sieges.
- **The game's own random rolls:** mental breaks, weather, inspirations, parties, prison breaks, slave rebellions, social fights, random illness and breakdowns. These don't go through the storyteller, so each kind needs its own Harmony hook. A roll becomes a proposal that the AI can release, delay, change or drop. The AI can also start one itself.
- **Mental breaks can't be held forever:** the AI can delay one by up to two in-game days. After that the game's normal roll takes over, so bad mood still matters.
- **The world map:** the AI can make two other factions hostile, neutral or allied, destroy a settlement, let another faction take it, found a new one near the colony, and set up a camp the player can raid. The game does all of this silently, so each step sends its own letter with a link to the place. Relations with the player stay with the goodwill step. Raid sources and condition causers are left out, because they attack outside our threat spacing.
- **Conditions such as a toxic fallout:** the AI starts them as events and can end them early. It can't end permanent ones, those of a quest or the scenario, and those a machine keeps up, because the machine makes them again in the next tick. The planetkiller is left out by name: ending it early would end the game at once. If a condition is over by the time the step runs, the player has what they paid for, so there is no excuse to read.
- **Lasting changes of a person:** the AI can give or take a trait, and move a skill or a passion. This never wears off and can't be undone, so there is one per event and one per person in 30 days, and only for the colony's own people. A new trait replaces the one opposite, because "kind" can't turn "abrasive" otherwise. Traits from genes stay, because they come and go with the gene, and so do those about whom somebody loves, which the game never offers in growth moments either.
- **Forced events:** anything a mod, scenario or accepted quest starts directly goes ahead, except a raid on the colony by a faction that has a truce with it (one from a quest still comes). One hook on `IncidentWorker.TryExecute` records most of them, and the AI plans around them. We can't tell a mod's scripted event from its private random timer, so both count as forced.
- **Direct consequences** such as wounds, starvation and fire spreading stay with the game.
- **AI unavailable:** the backup storyteller and the game's own rolls take over.
- **Another storyteller chosen:** only what the player was promised in a letter still comes. Held rolls go back to the game's dice. The choice counts once the game's storyteller page is closed.
- **Weather left to the game:** the AI is neither told nor asked about it, and can't change it with a step either.

### Other mods' events
Read every `IncidentDef` and `QuestScriptDef` when the game loads and hard-code none. In a library of 1,416 installed mods, 64 add about 278 events on top of the 91 in the base game and DLCs. Almost none have a description, so send name, letter text, category and source mod. Leave out events with a base chance of 0 by default, because their mod normally starts them itself.

### Custom events: recipes
Decided: the AI writes events as data, not code. A recipe is a list of steps made from building blocks we write and test (letter with choices, any event, items, illness, faction relations, settlements, camps, weather, delay). The consequences sit inside each choice.

- **Check:** all names exist, strength is within limits, it fits the current colony.
- **Repair:** on failure, send the errors back once, then fall back to a normal event.
- **Run:** each step is isolated. Recipes are stored as text in the save.

Tested outside the game on a made-up colony: linking steps by ID gave 2 of 6 valid recipes, nesting them inside choices gave 4 of 6. The checker caught every bad one.

### Custom events written as code (an experimental add-on)
Decided on 25 December 2026: a mod of its own (`custom-events/`). It compiles code while the game runs and starts a hidden second game, which looks suspicious while fake mods with malware are appearing on the Workshop (since 30 November 2026). So Unwritten itself ships without a compiler and without any of this, and only the add-on carries the warnings. It is still off until the player switches it on.

- **How it joins:** `AddOn.cs` in Unwritten is a class that does nothing. The add-on puts `Workshop` in its place (`AddOn.Make`), adds the step `custom` to `Steps.Blocks` and names the models it uses. It sees Unwritten's internals (`InternalsVisibleTo`), so both have to be built and published from the same state. Steam may still update one before the other. So each build of Unwritten has a number (`NumberTheCode` in its project file), the add-on keeps the one it was built with, and stays off when they differ. Without that, one missing method in `Tick` would stop the whole storyteller.
- **Saves:** the add-on writes its node `workshop` into the data of `GameMaster`. Without the add-on nobody reads it there: the game reports an error for every class it can't find, also for a `GameComponent`. Plans with a step nobody knows are cancelled when the colony loads (`Steps.Known`). The game keeps old letters for a long time, so `LostLetters` turns the add-on's into ordinary ones. That is a patch and no `BackCompatibilityConverter`, because the game skips those when the mod list hasn't changed.
- **Its settings** are on the Advanced page of Unwritten, as decided by the user (`UnwrittenMod.AddOnPage`), but in a file of their own. Only when its version doesn't fit it has a page of its own, which says so. `Dialog_CustomEvents` comes up once after the welcome, says what the add-on does and leads to the switch.
- **Mod list:** without Harmony or Unwritten the add-on stays off (`IfModActiveAll`).

Recipes only combine what we built. As a last resort the AI may also invent an event of its own, which is real C# code. Decided order: events and quests of the game, then recipes, and code only if the heart of the idea is impossible with both. Made at least 3 days ahead, so there is time to test it:

1. **Idea:** a plan may contain `custom`: missing (what events and recipes can't do, no idea is taken without it), title, in_days (3 to 15) and the idea in words.
2. **Writing** (`EventWriter.cs`): a second talk, with its own rules (`EventProtocol.cs`) and model. The AI looks up what the game offers (`EventReference.cs` reads it from the running game, because models remember older versions) and sends one class, `Event : StoryEvent`.
3. **Check** (`custom-events/compiler/`, `Allowed.cs`): compiled with Roslyn in memory. The reference tables of the finished library may only name what is on the allow list: no files, network, processes, reflection or threads. This is the part that protects the computer, so read a type's members before adding it.
   `CheckWrites` reads the source and refuses changes to definitions and to the game's static fields (`GenAdj.CardinalDirections.Shuffle()`), which would last until the game is restarted. It also refuses changes to the lists the game keeps (`ThingsOfDef(...).RemoveAll` once lost all steel for good): every list from a member of the game counts as one, except those in `Changeable` and what a pawn carries. It follows a variable only to the value it is declared with. Of the static properties of allowed types only `Rand.Seed` can be set, and that is refused by name: check this again when adding a type.
4. **Rehearsal** (`Rehearsal.cs`): a hidden second copy of the game (`-headless`) loads a copy of the colony with the same mods, runs the event, saves and loads in the middle, tries every answer to the first question and looks for new errors, too many enemies or gifts, direct kills and slowdowns.
5. **Fixing:** problems go back to Claude, six times at most. Only what passes is put on the calendar (`Workshop.cs`).

- Approved code is stored in the player's config folder and the save only holds its fingerprint. So a save from someone else can't bring code, and on another computer the event is dropped.
- The event keeps nothing but texts in `Memory`, so its class never gets into a save.
- When it happens, the game is saved first ("Before a custom event"), a loop that never ends is stopped, and an error ends the event.
- They use the service the player chose. After a change the next request goes to the new one, and nothing is written again. The models for writing and for fixing them can be set on their own.
- They may only use half of the request limit, the rest is for planning. After each one, made or given up, the next idea waits a week.
- Nobody plays in the hidden copy, so what depends on the player (rescuing, capturing) is not rehearsed, only the answers to letters are.
- In the hidden copy no storyteller sends anything, and the man in black stays away too. They would get in the event's way.
- **What counts as the event's:** gifts are what the colony owns more right after a call of the event than right before it. Enemies are those it made, brought in or turned in a call, and those that come out of things it placed (hives). What fallen enemies drop, what the colony makes, and raids, hives and quests that come by themselves don't count. A new error is checked by playing the same time once more without the event: if it shows up there too, it belongs to another mod.
- So these slip through: valuables that a visitor the event sent only drops later, and enemies that come later through a quest or a condition on the map it started.
- The hidden copy loads "autostart" by itself, which needs dev mode in its own Prefs. In a small colony it was ready after 10 s and used 1 GB instead of 2.
- `LongEventHandler` waits until the window is drawn, so never use it for something that must also work while the screen is locked. The hidden copy never draws, so it empties the text, otherwise the first autosave would block it forever.
- The hidden copy gets the settings of a mod only if none of its code names a network class (`CanGoOnline`), because API keys look like any other setting. So RimTalk, Camera+ and our own mod run with their defaults there. Any other file in the config folder stays behind too, also those a mod names itself.
- Not proven: big modded colonies, where the copy needs more memory and time, and mods that write outside the save data folder.

### Harness
A small loop of our own. The AI answers each round with either lookups (a colonist, a faction, an event search) or a finished plan. The mod answers lookups from the live game, twice at most, and sends checker errors back once.

**People:** everybody has one line in the report. The lookup `colonist` gives the whole file of one person, up to 6,000 characters (about 1,500 tokens), or more on one topic with a word after the name ("#123 health"). It also finds prisoners, guests, visitors, faction leaders, relatives, the kidnapped and the dead, but steps can only be about the player's own people, or bring a lost one home. The rules ask for it before the AI writes something personal. With RimTalk, the file also has the personality text of that mod, under the traits. It is not in the lines of the report, because those cost tokens with every plan. RimTalk's API has no call to read it (v1.4.10), so `Character.cs` looks for a condition with a text field named `Personality`. RimTalk gives somebody a personality when it first needs one, so it can be missing at first. `test.ps1` uses a stand-in for it, and with `-WorkshopMods 2009463077,3551203752` the real RimTalk (its checks passed with v1.4.10, without a key, so it sends nothing). In a small try with real answers (Sonnet, low effort, 3 for each of two opposite personalities and 3 without), every scene about a colonist fitted the personality.

**Language:** the last line of the report names the language of the game, and the rules say to write everything the player reads in it (`Briefing.Language`). Names, internal names and the JSON stay as they are. The AI writes people as "Rose #123" in every language. The number is removed before the player sees it, also next to letters of a language without spaces, and when the name has another ending (`Text.EndsWithName`). The mod's own texts come from `mod/Languages`, see below.

**Translations:** each text the player reads is a `Phrase`: a key of the language files with what is filled in. The same event line goes to the player in their language (`Shown`) and to the AI, the log and the problem report in English (`English`), so the mod's own words in the AI's report don't change with the language. Names of things in the game do, as before, and so does the storyteller's own. Saves keep both: the English words under the old name, and the key with its parts in a second field, so a colony follows when the language is changed, and an older version can still read it. The game's own formatter is not used, because it works on one thread only and writes a capital after every colon, also in `http://localhost`. So there are no forms for plural or gender, and the texts are worded around that. The languages were chosen by players: Steam reviews by language in October 2026 (SteamPeaks) put Simplified Chinese (32,409), Russian (22,175), Korean (8,495), Spanish (5,741) and Brazilian Portuguese (4,792) after English (143,267). German had no number there, and is in because its long words test the windows. Japanese, French and Polish came next, without looking up a number. All were made by AI on 26 December 2026 with the game's official translations as a word list, and nobody who speaks them has checked them. `About.xml` can't be translated, and the add-on for custom events is still English.

**Broken mods:** every part, line and fact of what the AI reads is guarded on its own (`Briefing.Safely`). What throws is left out, with one warning in the log.

Claude Code is used only as "text in, JSON out", with its own tools switched off, so no MCP server is needed. Codex and Antigravity are used the same way.

Tested outside the game: 4 of 4 runs gave a valid recipe first time, in 8 to 13 seconds. Sonnet used one lookup round each time; Haiku used none.

### Saving tokens
Looked into on 26 December 2026, with real requests to Claude Code 2.1.358. The report is about two thirds of what a plan costs and the answer most of the rest. The rules cost next to nothing while they are cached, so shortening them, or sending parts of them only sometimes, is not worth it.

- **A shorter report was tried and mostly taken back.** Headings saved up to a quarter of a list, but the AI read it less reliably: with one heading per day, Sonnet and gemma4:12b now and then named the wrong day. With one per mod, gemma4:12b named the right mod for 49 of 64 events, against 62 with the mod on each line. With one line per faction, Sonnet left out or added some of those it is hostile to. So each line says everything itself.
- **Days change at midnight** (`Briefing.Day`), not at 6 as the game counts from the start of a colony, because "day 65, 4h" was taken for the next day. That holds for the time zone the colony started in.
- **Follow-ups:** what is added to a talk is a part of its own (`Programs.Ask`), because Claude's cache matches only whole parts. No part may end with a line break: it melts into those at the start of the next part, and the report is paid again (measured: 13,500 tokens from the cache without it, 6,400 with it). As one text that grows, the report was paid again with every lookup and correction. Each model and reasoning level has its own cache, so with another model for corrections it still is. Everybody else gets one text, except OpenAI, and Claude and GPT through OpenRouter (`WebAi.Ask`).
- **Session title:** Claude Code sends the whole report a second time, to Haiku, to give the session a name. `CLAUDE_CODE_DISABLE_TERMINAL_TITLE` stops it.
- **Cache for 5 minutes, not an hour** (`CLAUDE_CODE_PROMPT_CACHE_TTL`): on a plan, Claude Code pays twice the price to keep something for an hour, and 1.25 times for 5 minutes. Only the rules are used again by the next plan. A plan comes about every 0.7 days of the game, which is 12 minutes at normal speed, 4 at fast and 2 at the fastest, pauses not counted. The input costs about a third less if the next plan comes within 5 minutes, and a little more if it takes longer.
- **Measured** on three saved colonies, Sonnet at low effort, 18 plans each: 21,900 tokens in for a request before and 14,100 after, 5.0 and 3.9 cents for a plan. All 36 plans were valid. That is almost only the session title. A lookup or correction then costs 1.5 to 2.2 cents instead of 3.9. With gemma4:12b, 30 plans each, there was no difference in quality either (47 and 48 mistakes to correct).
- **Not known:** how much a plan's limits count what is read from the cache. Anthropic doesn't say.

What each service reuses of an earlier request (27 December 2026). The programs, the local model and OpenAI are measured. The other web services are only read up, not tried with a key. Once somebody has one, look at the service's own usage page (OpenRouter: Activity, Mistral: Admin Panel, API, Usage). A problem report shows `cached_tokens` only when no usable answer came.

- **Claude Code:** the rules in the next plan (42% of what is sent), and all but the new part in a follow-up (82%). Nothing left to gain.
- **Codex:** nothing of ours, not even in an exact repeat, because every `codex exec` has its own cache key and 0.180 has no setting for it. One thread kept open in `codex app-server` brought follow-ups to about 83%, but not new plans, and it can't ignore the player's settings file. Follow-ups are about one request in six, so it is not worth it now.
- **OpenAI** (GPT-6 Luna and GPT-6.2 Sol, 33 requests): the next plan reuses the rules by itself (43% of what is sent), though the documentation says they need a mark. With a mark it is the same. A follow-up reused only the rules too (36%) as long as it made the report's message longer. As its own message it reuses all that came before (82%), and costs about two thirds less to read.
- **OpenRouter:** Claude keeps only what is marked. The rules are kept for an hour (stored at 2 times the price, read at a tenth or less), because plans are often more than 5 minutes apart. By the price list this pays off from about the third plan, if each comes within an hour of the one before: 5 plans in a row then cost a quarter less to read, a single one a third more. The mark on the last message, for 5 minutes, is about even for plans and saves a lot when a custom event is written. `session_id` keeps the requests at the same provider, which has the cache.
- **Mistral** wants a `prompt_cache_key`. **DeepSeek, Qwen and Gemini** find what is the same by themselves. Through OpenRouter, Qwen 4 Max probably reuses nothing, because it wants marks there and is not in the list of models that take them. Grok probably reuses only the rules.
- **Local models:** follow-ups take 0.7 s to read instead of 5.5 s. Muse Glimmer reads every new plan from the start, rules included, because it can only go on from near the end of the last one. Nothing we send changes that.
- **The report stays in its order.** With what changes least first, about a quarter of it could be reused by the next plan. That is 8 to 12% of the cost, only at services that match any beginning, and the AI would read a different report.

### What it costs with an API key
- **Tokens, not guesses:** every answer says how many tokens it used, also a useless one. Claude Code (`modelUsage`, with `costBasis`) and OpenRouter (`usage.cost`) report the amount too. For the others the price list is in `Costs.cs`, with its sources and date. Look the prices up again now and then, and when a model is added. Without a price only the tokens are shown.
- **"So far"** means every request to that service, in all colonies, since the first one counted. It is kept in the mod's settings: in a save, loading an older one would make spent money disappear.
- **Too low by:** requests that end without an answer (a time limit, a cancelled plan), because nobody says what they used. **Too high by:** discounts and free quotas.
- Not yet tried with a real key. The answers in the tests are from the documentation, and one amount is from a real Claude Code session.

### Memory
Each part has a size limit, so the briefing doesn't grow with the colony's age. What is left out is counted:

- **Chronicle:** the whole game in brief. The mod itself records deaths, births and marriages. Only what the AI reads is shortened (`chronicle`): its own lines by itself when they get too long, the recorded ones to the latest. The player's Colony history (`history`) keeps every line.
- **Recent days:** detailed events from the last 7 days (a setting). The AI condenses older ones into the chronicle during its normal planning call. What doesn't fit waits for the next one.
- **Colony now:** people, mood, food, wealth and threats, and a line for each other colony and caravan.
- **Story notes:** the AI's open plot threads, one line each with the day it began, up to 2,000 characters.
- **Its own plans:** what waits, with the steps still to come, and letters the player has not answered. What steps did without a letter (goodwill, mood, items, weather) goes into the log, and so do decisions about held rolls and cancelled plans.
- **Fights** (`Fights.cs`): one record per fight and map, looked at every 250 ticks. The last 5 are in the report, 40 are kept, and older ones are only counted.
  - A fight begins when the game itself sees a danger on the map, or prisoners break out. It ends after 750 quiet ticks, or 2,000 while somebody is still running away. That is shorter than the wait before the next plan, so the plan knows how it ended.
  - For another day it follows who is captured or dies of their wounds. Whoever is only downed after the fight doesn't change it: that is mostly surgery.
  - Who leaves the map unharmed still counts as able to fight, so a caravan that sets out is no loss. But if one of us is downed or killed there while nobody able is left on the map, the fight is lost. Slaves in revolt are enemies, also when they die.
  - The verdict comes from the numbers only (`Fight.Judge`). A single mad animal, or a breakdown that harms nobody, leaves no record.
  - A mechanoid cluster that only guards its place counts once it attacks. How closed the walls are is left out, because there is no cheap and reliable way to tell.
- **Chapters:** short stories the player asks for, one request each. They are made from the full log, but only from the lines marked `told`: what the player saw too. The AI's decisions, cancelled plans and quiet events are in the log as well and must stay out, so a new kind of line is left out until it is marked.

Keep the full log in the save, but never send all of it. The game's own archive keeps only the last 200 unpinned messages.

### Tests
- `dotnet run --project tests`: a few seconds, without the game. Never two at once from the same checkout. `dotnet run --project tests -- ask codex gpt-6-luna low report.txt` sends one real report to any service.
- `./test.ps1`: about a minute, in the real game with a fake Claude and without the add-on. It uses a small muted window and a separate save folder, prints PASS or FAIL, and saves screenshots in `%TEMP%\unwritten-test\<checkout>\test\Screenshots` (not while the screen is locked). It points `Mods\Unwritten` and `Mods\UnwrittenCustomEvents` at this checkout, so the player's own game loads the version tested last.
  - **Several at once:** different tests, or the same one from different checkouts. The game looks for its mods next to its own program, so every run gets a game folder of its own in `%TEMP%\unwritten-game`, made of links (no space, half a second), with a copy of the mod, and with `-Custom` of the add-on. It is removed at the end. All games also write to the same `Player.log`, so tests use `-NoFileLog` and keep the output in their own folder.
  - Only builds of the same checkout take turns. At most three games run at a time (`$slots`), because of memory. `-Bench` waits until no other test runs, because it measures time. All of them wait while the player's own game is open.
  The THREATS part of the report for Cassandra, Phoebe and Randy ends up in `%TEMP%\unwritten-test\<checkout>\test\threats.txt`.
- `./test.ps1 -Custom`: a few minutes. Custom events from idea to event, with a real rehearsal in a hidden second copy. Then the game loads that colony without the add-on, and saves and loads it with the add-on again.
- `./test.ps1 -Mods -WorkshopMods 2009463077,<id>,...`: about a minute. Tries every event, item, faction and storyteller of these mods, Harmony first and then in load order. What came of each is in `%TEMP%\unwritten-test\<checkout>\mods\mods.txt`, the AI's report in `report.txt`. `-Name` gives another folder, so several can run at once. `-WorkshopDir` takes mods from another folder than Steam's. Events that behave as those of awkward mods do are also in the normal test (`OddEvents`).
- `./test.ps1 -Bench`: about half a minute. Measures how long each part of the mod keeps the game waiting, in a colony with a full history. Compare it before and after a change.
- `./test.ps1 -Live -Idea "..." -Model opus -MaxCalls 12`: the real Claude Code writes one custom event. The talk and the code end up in `%TEMP%\unwritten-test\<checkout>\custom\live`. Uses the plan.
- `./test.ps1 -Live -Model sonnet -Effort low`: a few days with the real Claude Code. Uses the plan. `-Service codex` or `-Service antigravity` with one of their models takes another plan, also for `-Long`.
- `./test.ps1 -Long`: a colony of seven plays 30 days without a person, to see how the story, the pacing and the difficulty hold up. `-Fake` does it for free, `-Continue` goes on from the last save. Other switches: `-Language 'German (Deutsch)'` (also for `-Live`), `-Days`, `-MaxCalls` (a hard stop for the whole run, by default three a day), `-Difficulty`, `-Backup`, `-Seed`, `-Model`, `-Effort`. `-Service local -Address ...` takes a local model. `-Continue -Compare "local|gemma4:12b|none","claude|sonnet|low" -Repeat 3` lets several models plan for the same moment of the last long run, or of the one in `-From`, with the prayer in `-Prayer`. The plans are checked but never happen, and end up in its folder `compare-<time>`.
  - Everything ends up in `%TEMP%\unwritten-long\<date-time>`, which no other test touches. Start with `summary.md`. `plans\` has every request, answer and accepted plan.
  - The colony is built by code (`Autopilot.cs`) and starts on day 60, only the clock is moved. The automatic player fights from behind sandbags, attacks sieges, fetches the downed, answers letters and accepts about half of the quests. It doesn't trade, travel, hunt or build more, and food, medicine and repair material are topped up when they run out. The summary lists each time.
  - The game stands still while the AI thinks. At this speed most of a day would pass during a request otherwise, and the pacing would say nothing. The limit per hour is replaced by `-MaxCalls`.
  - The seed fixes the world, the map and the player's choices. The game's own dice and the AI still differ from run to run.
  - The game draws people where they were while time is paused, and the tests always move time themselves. So a test has to reset `pawn.Drawer.tweener` before a screenshot.

## Before publishing
- **Version:** `modVersion` in both `About.xml` files, always the same number (the offline tests check it). The game shows it in the mod list, and the build puts it with the commit into `Unwritten.dll`, where the problem report reads it. Raise it before each upload.
- **Names:** until 25 December 2026 the mod and its repo were called Rim Slop. Old links to the repo lead to the new one, as long as nobody makes a new repo with the old name. Colonies and settings from before are not carried over, because nobody else had the mod. From the first upload on, `packageId`, namespace, def names, `UnwrittenMod` (part of the settings file's name) and the folders for portraits and events have to stay, or players lose their colonies, settings or files. A checkout from before needs its `Assemblies` and `Compiler` folders deleted once, or the old DLLs load too.
- **Private paths:** the debug data inside our DLLs (it gives error logs their line numbers) held the builder's folder and user name. `PathMap` in all project files removes it, and Source Link is off because its data held the path too. `DeterministicSourcePaths` is no alternative: without `.git` it leaves the path in. After changing such a property on the command line only, build with `--no-incremental`, otherwise the old DLL stays. The tests check the built DLLs, so build before testing and publishing.
- **Two mods:** publish `mod` and `custom-events/mod` from the same build, and Unwritten first. Always both, even when only one changed: the add-on stays off with any other build of Unwritten. The add-on then needs the Workshop address of Unwritten in its `About.xml`. The offline tests check that Unwritten can't load code and has nothing of custom events in it. A `mod/Compiler` from before the split has to go.
- **Pictures:** `design/render.ps1` draws the Workshop preview and the mod icon from the files next to it. The title is the name in `About.xml` up to a colon, so run it again after a rename. The colony is a real screenshot of a staged scene, the rest is drawn by AI. Fake mods made AI thumbnails suspicious, so put ordinary screenshots on the Workshop page too.
- **Compiler:** the add-on needs `custom-events/mod/Compiler` (about 10 MB, `dotnet build custom-events/compiler -c Release`). The build puts Roslyn's licence text (MIT) and the third-party notices from its package next to it.
- **Claude:** Anthropic's [rules](https://code.claude.com/docs/en/legal-and-compliance) don't let third-party developers offer Claude login or route requests through users' plans without approval. Starting the player's own unmodified Claude Code is a grey area. Decided on 25 December 2026: do as T3 Code does, which starts the player's own Claude Code too. That is no guarantee: [one of its users](https://github.com/pingdotgg/t3code/issues/52859) reports a Claude account put on hold, cause unknown. Never read or store login tokens.
- **Claude, the clauses that matter** (read on 26 December 2026): developers "should use API key authentication" and may not "route requests through" plans on behalf of their users. The consumer terms forbid helping others to use Claude automatically, except with a key or where Anthropic allows it. On our side: users may sign in to the unmodified Claude Code themselves. Free or hobby projects get no exception. Ask Anthropic before the upload to Steam.
- **ChatGPT:** OpenAI lets "local or open-source" apps that already use the Codex sign-in [go on](https://learn.chatgpt.com/docs/app-server), and recommends Sign in with ChatGPT. It has a [plan sign-in for open-source and local apps](https://developers.openai.com/siwc/token-sharing-open-source). Exact eligibility is unconfirmed.
- **Licence:** MIT, in the repo and in both mod folders, because players on the Workshop never see the repo. Only for what is ours. Roslyn (MIT) keeps its own.
- **Custom events add-on:** better not on the Workshop for now. It compiles code and starts a hidden game, which can look like malware.
- **RimWorld [licence](https://rimworldgame.com/eula/):** the mod must be free, contain no substantial part of the game's code or art, and show Ludeon's disclaimer.

## Open decisions
- Are the defaults right (one plan per in-game day, Sonnet, low reasoning, 40 requests per hour)? Needs real play.
- Do the personalities hold up over weeks? They were tried on single reports only.
