# Unwritten: AI Storyteller

A RimWorld 1.7 mod that makes an AI the storyteller. It reads what is going on in your colony and decides what happens next: raids, traders, quests, weather, breakdowns, and events it makes up itself. It runs for free with OpenRouter or a model on your own computer, or on an AI plan or API key you already have.

**Status:** playable, but early. Balance and very long games are not proven yet. Built and tested on Windows only.

To make your mod work with it, translate it or change its code, see [CONTRIBUTING.md](CONTRIBUTING.md).

## Install

You need RimWorld 1.7 and [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077). DLCs are optional.

1. Download `Unwritten-<version>.zip` from [Releases](https://github.com/Sy101/unwritten/releases), not the source code.
2. Unpack it into RimWorld's `Mods` folder, by default `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods`.
3. Turn on Harmony and Unwritten in the game's mod list.

If there is no release yet, or you want the newest state, [build it](CONTRIBUTING.md#build), copy the `mod` folder into `Mods` and name it `Unwritten`.

## Choose an AI

A small window comes up in the first colony you play with the mod. The same page is later under **Options > Mod options > Unwritten**.

1. Click **Connect your AI**. If Ollama or LM Studio is already running with a model, it is chosen for you. Otherwise pick one:
   - **Free models from OpenRouter:** click **Sign in with your browser** and approve it there ([what to expect](#free-models-from-openrouter)).
   - **A model on your own computer:** click **Set it up** ([which model to take](#set-up-a-local-model)), or choose a [program](#other-local-programs) under **Found on this computer**.
   - **Other ways:** a plan or key you already have.
2. Click **Test the connection**. For a plan or Claude Code this only checks that you are signed in, and costs nothing. For the others it sends one very short request.
3. Close the settings, and pick an AI storyteller if you haven't yet.

| Service | What you need |
|---|---|
| OpenRouter's free models | A free [OpenRouter](https://openrouter.ai) account |
| Local model, free | [Ollama](https://ollama.com), [LM Studio](https://lmstudio.ai) with its server started, or [another program](#other-local-programs). Except in Ollama, set the context length to 32,000 tokens or more |
| Claude plan | [Claude Code](https://code.claude.com/docs), signed in |
| ChatGPT plan | [Codex](https://github.com/openai/codex), signed in |
| Google AI plan | [Antigravity](https://antigravity.google), signed in. **The riskiest choice**, see below |
| Claude Code with an API key or cloud service, paid per request | [Claude Code](https://code.claude.com/docs), set up with your key. The mod never sees it |
| API key, paid per request | A key from OpenAI, Qwen, Mistral, DeepSeek or OpenRouter. Click **Get a key**, copy it there, then click **Paste** |

The Claude plan is the best tested. The ChatGPT and Gemini models in the list have each run a colony for a few days, and OpenAI keys are tested too. LM Studio, OpenRouter, and keys for Qwen, Mistral, DeepSeek and Claude Code have not yet made a real plan.

### The risk of using a plan

**Use a plan at your own risk.** No company has approved this mod. We know of no confirmed ban for using a Claude or ChatGPT plan like this, but can't rule it out:

- **Claude:** Anthropic asks developers to use API keys. Starting your own Claude Code, as this mod does, is a grey area. One user of a similar app reports that their account was put on hold, for an unknown reason.
- **ChatGPT:** OpenAI lets existing local and open-source apps use a plan through Codex, but doesn't say clearly whether new ones may.
- **Google AI:** Google doesn't allow apps that only pass requests on to Antigravity's models, and this mod comes close to that. Some users of similar setups report that they were suspended.

A local model is safest, because no company's account is involved. Next is an API key, which is what most companies want apps to use. There is no Gemini key here, because Google's API is not for consumer use, nor for apps that people under 18 are likely to use. Check your service's terms, also for your age: Claude, Google, OpenRouter and Ollama ask for 18 or older.

The mod starts the company's own program on your computer and tells Claude Code and Codex that it is the one asking. It never reads your login. The Claude and ChatGPT plan services ignore any API key on your computer, because it would cost extra. With a plan, nothing is sent until you click **Send** in a letter on the right of the screen, unless you switch off **Ask me before sending** under **Advanced**. One click covers a whole plan for the story: what the AI looks up or corrects for it is sent without asking again. Another AI, the next plan, fact checks and custom events each ask for themselves.

## Free models from OpenRouter

A good way to try the mod, but less dependable than a plan or a local model.

- **How much:** 50 requests a day, enough for about 20 days in the game. If you ever buy credits for $10, it is 1,000 a day.
- **How good:** the best free model, GLM, is nearly always overloaded. Then a small one made for programming, Flint, takes its place.
- **Who reads along:** OpenRouter and the company that runs the model. The mod only allows companies that, according to OpenRouter, don't train their AI with it. The one behind Flint keeps it for up to 30 days.
- **Spending limit:** keep the $5 limit that the sign-in page suggests, in case you have credits and choose a paid model by mistake.
- **Almost free:** with credits, choose **Newest DeepSeek Flash** under **Model**. A plan costs less than a cent (price of 28 December 2026), and it is overloaded less often.

To take the access away, delete the key named "Unwritten" on OpenRouter's [page of keys](https://openrouter.ai/settings/keys).

## Set up a local model

Free and private, but it needs a good graphics card. Of more than ten open models we compared, the best that leaves room for the game is a small version of **Muse Glimmer 1.5 30B**. Its stories are good, though not as good as a Claude plan's, and now and then it gets a fact about your colony wrong.

| Memory of your graphics card | Take | Time for a plan |
|---|---|---|
| 16 GB or more | The file ending in `IQ3_XXS.gguf` (12.6 GB) | About 30 seconds |
| 12 GB | The file ending in `IQ2_XS.gguf` (11.0 GB), which makes more mistakes | About 50 seconds (estimated) |
| Less | Another service, such as [OpenRouter's free models](#free-models-from-openrouter). Models that fit are slow or get too much wrong | |

Windows shows the memory in Task Manager, under **Performance > GPU**, as dedicated GPU memory.

1. Install [Ollama](https://ollama.com/download). The mod sets the context length it needs by itself. If another mod uses the same model, also set it to 32k in Ollama's settings, or the model is loaded again each time they take turns.
2. Download the file from [Hugging Face](https://huggingface.co/ISTA-DASLab/Muse-Glimmer-1.5-30B-GSQ-RCO-GGUF/tree/main) into an empty folder. Don't use `ollama pull`: the reasoning level then doesn't work, and the model takes 2 GB more.
3. In the same folder, make a text file called `muse.txt` with these lines. For the other file, change the name in the first line.

   ```
   FROM ./Muse-Glimmer-1.5-30B-GSQ-RCO-IQ3_XXS.gguf
   RENDERER glimmer-1.5
   PARSER glimmer
   PARAMETER temperature 1
   PARAMETER top_k 64
   PARAMETER top_p 0.95
   ```

4. Open a terminal in that folder (in Windows 11, right-click in it and choose **Open in Terminal**) and run `ollama create muse-small -f muse.txt`. After that you can delete the download.
5. In the mod's settings, click **Set it up** under **A model on your own computer**, or choose **Local model** under **AI service**. Pick `muse-small` under **Model**, unless it is already chosen. Leave the reasoning level, under **Advanced**, on **Low**.

The game, your mods and the model have to fit on the graphics card together, or a plan takes minutes. If Task Manager shows the dedicated GPU memory as full, close other programs that use the card, or take the smaller file.

### Other local programs

The mod also finds LM Studio Bionic, KoboldCpp, llama.cpp, Jan, TextGen, LocalAI and vLLM while they run with a model loaded at their default port. If yours uses another port, or wants an API key as TabbyAPI does, type its address under **Address**, for example `http://localhost:5000/v1`. The key goes under **Advanced**.

- **Any program but Ollama:** set the context length to 32,000 tokens or more.
- **KoboldCpp:** also raise **Default Gen Amt** to 8192, or longer answers are cut off.
- **Jan:** start its local API server first. Models that Jan only passes on to an online service are not listed.

We have only tried Ollama with real models. The others are built from their documentation.

## Play

1. Pick an [AI storyteller](#storytellers), a **difficulty** and a [backup storyteller](#difficulty-and-backup-storyteller), for a new colony or on the storyteller screen of a running game. You can change all three at any time.
2. Play as usual. The AI makes a plan about once per in-game day, and sooner after big moments such as a wedding, a birth, a death or the end of a fight. Weddings, births (except from growth vats) and losses in your colony get a letter of their own.
3. Some letters let you choose. The price is on the choice, and the last one is always free. If the story waits for you, an alert on the right shows the time left.

The **Story** tab at the bottom of the screen shows what the AI decided and why, the history of your colony, and what is coming up (hidden until you ask for spoilers). **Write a chapter** there lets your storyteller tell what happened since the last one, in about 500 words. That sends one request, or two with the [fact check](#settings-worth-knowing).

With any other storyteller, such as Cassandra, the AI does nothing. The **Story** tab then leads you to the storyteller screen and, if you have none yet, to the choice of an AI. What the AI told before stays there to read.

If the AI can't be reached or you hit your request limit, an alert tells you, and your backup storyteller stands in once the last plan has run out. The AI takes over again by itself. You can also list [other AIs to try first](#other-ais-to-try-first).

## Storytellers

It is always the AI you chose, but with a different personality:

| Storyteller | What they want | What to expect |
|---|---|---|
| Large Language Muffalo | A fair story | Balanced. Or write a **personality of your own** with **Personality** on the storyteller screen, and give it a picture with **Portrait** (PNG or JPG) |
| Martha Mercy | You to feel at home | Guests, gifts and small worries. Few and weak big threats, and help when things go wrong |
| Selma Saga | A tale worth telling | Few events, linked into threads that build up to a climax. Old enemies come back |
| Jasper Jest | To laugh | Gifts with a catch, odd things at odd times, luck as absurd as the disasters |
| Viktor Valor | A worthy opponent | Many fights, most of them announced, and rewards for winning. No plagues, and he never strikes those who are down |
| Drusilla Dread | You to suffer | One misery on top of the other, aimed at what your colonists love, and big threats as often as allowed |

If you switch, the new one plans within a few in-game hours and decides what stays of the old story. No personality can break the [limits on threats](#difficulty-and-backup-storyteller).

## What the storyteller should know

Under **What the storyteller should know** in the **Story** tab you can write what always holds for this colony. For example: "We are exiled nobles. No insect attacks. Leave Ann's baby out of it." It counts from the next plan on, for all six AI storytellers.

It is a request, not a switch, so now and then something can slip through. Your backup storyteller, quests, other mods and the game itself don't read it.

## Prayers and rituals

To your colony, the storyteller is a higher being. They can beg, offer a deal, give thanks or defy it, all in your own words, and it answers in character. Expect a price, a catch, a no, or to be ignored, except from the kind ones.

- **Prayer:** select your leader or a moral guide and click **Pray**, once a day. The answer comes with the next plan, at no extra request. Without Ideology, every colonist can pray. If you have no leader yet, switch on **Everyone can pray** in the settings.
- **Ritual:** after a ritual that went well, the storyteller listens for half a day. Open the letter to speak to it. The next plan then comes earlier, which can cost an extra request.

## What your storyteller remembers

How you speak to your storyteller, and what your colony does, can win them over or start a grudge. Each has their own values: put a harmless prisoner to death, and Drusilla is delighted while Martha and Viktor hold it against you. The **Story** tab shows how they feel.

It changes their tone, what they ask for a favour, whom they send, and the kind of trouble. It never brings more, earlier or stronger threats, or bigger gifts. To make up, apologise, give thanks, or do something they love. A fresh grudge is mostly gone after about a season, a bitter one can take most of a year or more. Each storyteller has their own memory of you.

## Difficulty and backup storyteller

These two decide how hard and how often threats come. The AI follows them more or less closely, depending on the storyteller and the story.

- **Difficulty** is the game's own, custom ones included. It sets how strong a normal threat is, and the least time between two big ones.
- **Backup storyteller** is any other storyteller, also from mods. It stands in when the AI is away, and its rhythm is the AI's reference. If it comes from a mod, that mod's special rules for it count all the time. It sets three limits that the AI can't break, the last three columns here:

| Backup storyteller | Usual rhythm of big threats | First one | Least time between two | Strongest event |
|---|---|---|---|---|
| Cassandra Classic (default) | 1 to 2 every 10.6 days | day 11 | 1.9 days | 130% of normal |
| Phoebe Chillax | 1 every 16 days | day 13 | 8 days | 130% |
| Randy Random | about 1 every 7 days, at random | day 1 | 1 day | 150% |

The difficulty can make the time between two longer, never shorter. At least:

| Community builder | Adventure story | Strive to survive | Blood and dust | Losing is fun |
|---|---|---|---|---|
| 6 days | 5 days | 3 days | 1.9 days | 1.4 days |

What you choose in a letter may come on top of that.

## Settings worth knowing

| Setting | Default | What it does |
|---|---|---|
| Model | Newest Sonnet, or the free models with OpenRouter | Small models are faster and use less of your plan. Large ones tell better stories |
| Request limit | 40 per real hour | A plan usually takes one or two |
| Days between plans | 1 | Shorter reacts faster and costs more |
| The AI also decides | all on | Untick mental breaks, weather and so on to leave them to the game's dice |
| Write to the storyteller directly | off | A **Talk** page in the Story tab, where you write to the AI as yourself. Every message is at least one request |
| Short remarks from the storyteller | on | One line at the top left now and then. No extra request, about 2% more tokens |
| Reminders about your open quests | off | Whoever asked for a quest sends word, or you hear that time is running out. No extra request |
| Your people talk about the story (RimTalk) | on | With [RimTalk](https://github.com/jlibrary/RimTalk) or [EchoColony](https://github.com/CarlosNahuelcoy/EchoColony), your colonists can talk about what you have already seen of the story. Makes that mod's requests up to about 350 tokens longer |
| Check the facts in each chapter | off | A second request corrects mistakes in each new chapter |
| Check the facts in each event before it comes | off | The AI writes ahead and sometimes forgets, so a letter can speak of an engagement after the wedding. One more request right before each event, or each later part of it, corrects that or leaves the event out. About two or three requests more per in-game day, each about a third as long as one for a plan |

Under **Advanced**:

| Setting | Default | What it does |
|---|---|---|
| Which model does what | all as planning | A model and a reasoning level each for planning (also chapters) and for correcting a plan (also for checking events) |
| Look for unusual events | on | The AI looks for events that fit your own people and neighbours. In a test, Claude Sonnet made clearly better plans this way but used about twice as many requests |
| How much the AI is told | | More detail gives a better picture and costs more |
| Ask me before sending | on with a plan, otherwise off | You start every plan with a click, which also covers what the AI looks up or corrects for it. If you don't, your backup storyteller takes over once the last plan has run out |

## Other AIs to try first

When your AI makes no plan, for example because it is overloaded, the next try comes a few in-game hours later. If you don't want to wait, list other AIs under **Advanced > Other AIs to try**. They are asked from top to bottom, before the [backup storyteller](#difficulty-and-backup-storyteller) takes over. An entry can also be the same service with another model.

- Each one asked gets the same report on your colony, and may cost money. The request limit counts all of them together.
- Adding a plan switches on **Ask me before sending** for all of them, unless you decided about that yourself. Each AI then waits for a click of its own.
- Chapters and custom events only use your first AI.

## Languages

The mod follows the language of your game: English, German, French, Spanish (Spain), Brazilian Portuguese, Polish, Russian, Japanese, Korean and Simplified Chinese. In any other language its windows are in English, but the AI still writes its events in your language. The [custom events](#custom-events-experimental-add-on) add-on is in English only.

The translations were made by AI, and no native speaker has checked them yet. If something reads wrong, please [correct it](CONTRIBUTING.md#translate-the-mod) or [tell us](https://github.com/Sy101/unwritten/issues).

## What an API key costs

With a key, the settings and the **Story** tab show the tokens used so far and an estimate of their cost, for each service and over all your colonies.

- Claude Code and OpenRouter report the cost themselves. For OpenAI, Qwen, Mistral and DeepSeek the mod uses the prices on their websites on 25 December 2026. For a model without a known price you only see the tokens.
- Requests that ended without an answer, discounts, free quotas, fees and taxes are not counted. Only your bill is exact.

## Custom events (experimental add-on)

**Unwritten: Custom Events** is a separate mod. Unwritten is complete without it, and can't run code from the AI.

**Know what it does before you turn it on:** it compiles and runs program code written by an AI on your computer, and it starts a second, hidden copy of RimWorld to test that code. It is experimental, and no check is perfect.

When nothing in the game fits the story, the AI may write a new event as code, 3 to 15 days ahead. The code may only use an approved part of the game: no files, internet or other programs. The hidden copy of RimWorld then plays it through with a copy of your colony, and only what passes ever happens.

Each one takes several requests, and memory for the second copy. Just before one starts, the game is saved as "Before a custom event", except in commitment mode. If you load that save, the event won't come again. Only Claude has written real ones so far, and big modded colonies are not tested.

1. Unpack `UnwrittenCustomEvents-<version>.zip` from the same [release](https://github.com/Sy101/unwritten/releases) as Unwritten into the `Mods` folder. The versions must match. If you build it yourself, copy `custom-events/mod` there as `UnwrittenCustomEvents`.
2. Turn it on below Unwritten in the mod list.
3. Switch it on under **Options > Mod options > Unwritten > Advanced**, before you load a colony that has custom events. With the switch off, one that is going on ends.

You can add or remove it in a running colony. Without it, custom events that were planned or going on are dropped.

## Privacy

The AI service gets what you write for the storyteller and a report on your colony: its people with their past, health, moods and relationships, their personality from RimTalk if you use that mod, weapons, fights, factions, quests, your colonies and caravans, and recent events. Each of the [other AIs](#other-ais-to-try-first) gets the same when it is asked. With a local model, nothing leaves your computer, unless your AI program itself passes requests on to an online service.

With RimTalk or EchoColony, what you have already seen of the story also goes to the AI service you chose **in that mod**, which can be another company. Switch it off under **Story** in the settings.

API keys are kept as plain text in the mod's settings file, so don't share that file.

## Problems

| You see | Do this |
|---|---|
| "... was not found" | Click **Open install page** in the settings, install the program and sign in. If you already have it, enter its location under **Advanced**. It must be the real program, not a `.cmd` or `.ps1` script |
| "... is not signed in with ..." | Click **Test the connection**, then **Copy command**, and follow the line below it. Check that you chose the right service: a plan and an API key are separate ones. Signing in with a key can switch all of your Claude Code to paid use |
| "The sign-in did not work" | Click **Sign in with your browser** again. You have five minutes, and the settings must stay open. If it still fails, click **Get a key**, copy it there, then click **Paste** |
| "OpenRouter said (429)" | The free models are overloaded, or your 50 requests for today are used up. Wait, or choose another model |
| "The request limit per ... is reached" | Wait, or raise the request limit |
| "... did not answer within ..." | Choose a smaller model or a lower reasoning level. For a local model, see also [whether it fits on the graphics card](#set-up-a-local-model) |
| "... read only part of the report" | Raise the context length in the program that runs your model |
| "... said (401)" or "(403)" | The API key is wrong. Copy it again from the service's page |
| "... said (402)" or "(429)", or that a limit is reached | A limit or your credit is used up. Wait, or top up at your AI service |
| "... said (500)", "(503)" or "(529)" | The service is overloaded. Try again later, or choose another model |
| "Could not reach ..." | Check your internet connection, or that the program with your local model is running |
| It got worse with an update | [Go back to an older version](#go-back-to-an-older-version) |
| Anything else | Click **Copy problem report** in the **Story** tab, then **Report it on GitHub**, and paste it into a new [issue](https://github.com/Sy101/unwritten/issues) |

Everyone can read an issue, so read the report before you post it. It has your colony and spoilers in it, but no API keys, user name or folder paths. If the game itself shows errors, add `Player.log` from `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs`. That one can contain your user name.

## Go back to an older version

1. Close the game, and copy your saves to a safe place. They are in `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Saves`.
2. Download `Unwritten-<version>.zip` from the older [release](https://github.com/Sy101/unwritten/releases), and the custom events add-on from the same one if you use it.
3. Delete the folders `Unwritten` and `UnwrittenCustomEvents` in RimWorld's `Mods` folder if they are there, and unpack the download.
4. Start the game, and choose your AI again in the mod's settings.

You can stay subscribed on the Workshop: the game uses the copy in the `Mods` folder, which Steam never changes. To get updates again, delete that folder.

An older version can usually open a newer save, but not every pair is tested. What it doesn't know is dropped, and the game can show red errors about it once. Versions up to 0.9.0 lose the plans, the story's memory, open questions, and the moods and opinions from the story, so load a save from before the update there.

## Uninstalling

You can unsubscribe or switch the mod off at any time. Your colony goes on with its **backup storyteller**, so if that one comes from a mod, keep that mod. The AI's plans, open questions, and the moods and opinions from its story are gone. If you put the mod back later, load an older save, or pick an AI storyteller again on the storyteller screen.

If your last save is from version 0.9.0 or older, load and save the colony once with a newer version first. Otherwise it logs red errors, and somebody who was praying in it stays broken.

## Legal

The code, texts and pictures of this mod are under the [MIT licence](LICENSE): do what you like with them, but keep the licence with your copy, including the line that names this mod and links to it. That goes for forks and for mods that take over larger parts. If you publish one, please also name Unwritten and link to it in your mod's description. There is no warranty, and you use it at your own risk.

The licence covers only what is ours, not what belongs to RimWorld, such as the screenshot in `design/colony.png`. The storytellers' portraits were made with AI. RimWorld's own [licence](https://rimworldgame.com/eula/) says that mods must be free. The custom events add-on comes with Microsoft's Roslyn, which has its own MIT licence next to it.

This is a hobby project. It is not affiliated with or endorsed by Anthropic, OpenAI, Google or any other AI company. You use your own account or key, and are responsible for its terms and costs.

Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
