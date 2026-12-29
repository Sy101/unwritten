# Unwritten: AI Storyteller

A RimWorld 1.7 mod that makes an AI the storyteller. It reads what is going on in your colony and decides what happens next: raids, traders, quests, weather, breakdowns, and events it makes up itself. It runs for free with OpenRouter or a model on your own computer, or on an AI plan or API key you already have.

**Status:** playable, but early. Balance and very long games are not proven yet. Built and tested on Windows only.

- [For players](#for-players)
- [How it works](#how-it-works)
- [For modders](#for-modders)

## For players

### Install

You need RimWorld 1.7 and [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077). Without Harmony the mod stays switched off. DLCs are optional.

Take `Unwritten-<version>.zip` from [Releases](https://github.com/Sy101/unwritten/releases), not the source code, and unpack it into RimWorld's `Mods` folder (by default `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods`). Then turn on Harmony and Unwritten in the game's mod list.

If there is no release yet, or you want the newest state, build it yourself:

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and subscribe to Harmony on Steam.
2. Download this repository and run this in its folder:
   ```
   dotnet build src -c Release
   ```
   If RimWorld is not in Steam's default folder, see [Build](#build).
3. Copy the `mod` folder into RimWorld's `Mods` folder and name it `Unwritten`.
4. Turn on Harmony and Unwritten in the game's mod list.

### Choose an AI

A small window comes up in the first colony you play with the mod.

1. Click **Connect your AI**. If Ollama or LM Studio is already running with a model, it is found and chosen for you. [Other programs](#other-local-programs) that run a model on your computer are listed under **Found on this computer**, and you choose one. Otherwise you choose between two free ways, or click **Other ways** for a plan or key you already have:
   - **Free models from OpenRouter:** click **Sign in with your browser** and approve it there. The mod then gets its key by itself ([what to expect](#free-models-from-openrouter)).
   - **A model on your own computer:** click **Set it up**, then **Get Ollama** or **Get LM Studio** ([which model to take](#set-up-a-local-model)).
   - **Other ways:** everything else from the list below. If you pick a plan, you first read what the risk is. Then use the button next to it: **Open install page** or **Get a key**.
2. Click **Test the connection**. For a plan or Claude Code it only checks that you are signed in, which costs nothing. If you are not, it gives you the command to sign in and says where to paste it. For the others it sends one very short request.
3. Close the settings, and pick an AI storyteller if you haven't yet.

You find the same page later under **Options > Mod options > Unwritten**. What you chose yourself is never changed.

| Service | What you need |
|---|---|
| OpenRouter's free models | A free [OpenRouter](https://openrouter.ai) account. You must be 18 or older |
| Claude plan | [Claude Code](https://code.claude.com/docs), signed in |
| ChatGPT plan | [Codex](https://github.com/openai/codex), signed in |
| Google AI plan | [Antigravity](https://antigravity.google), signed in. **The riskiest choice:** users of similar setups report that Google suspended them from Antigravity |
| Local model, free | [Ollama](https://ollama.com) or [LM Studio](https://lmstudio.ai) with a model downloaded, and its context length set to 32,000 tokens or more. In LM Studio, also start the server. [Other programs](#other-local-programs) work too. If you have several models, pick one under **Model**. [Which model to take](#set-up-a-local-model) |
| Claude Code with an API key or cloud service, paid per request | [Claude Code](https://code.claude.com/docs), set up with your key. The mod never sees it |
| API key, paid per request | A key from OpenAI, Qwen, Mistral, DeepSeek or OpenRouter. Click **Get a key**, copy it there, then click **Paste** |

The Claude plan is the best tested. All ChatGPT and Gemini models in the list have run a colony for a few days in our tests. API keys from OpenAI are tested too. LM Studio, OpenRouter (its free models too), and keys for Qwen, Mistral, DeepSeek and Claude Code, have not yet made a real plan.

Using a plan starts that company's own program on your computer. The mod never reads your login, and tells Claude Code and Codex that it is the one asking. The Claude and ChatGPT plan services use only the plan: an API key or cloud service set up on your computer is ignored, because it would cost extra.

**Use a plan at your own risk.** With a plan, nothing is sent on its own: the mod waits until you click **Send**. You get a letter on the right of the screen, where your events appear, whenever it wants to ask something. To let it ask by itself, switch off **Ask me before each request** under **Advanced**.

No company has approved this mod. We know of no confirmed ban for using a Claude or ChatGPT plan like this, but can't rule it out:

- **Claude:** Anthropic asks developers to use API keys. Starting your own Claude Code, as this mod does, is a grey area. One user of a similar app reports that their account was put on hold, for an unknown reason.
- **ChatGPT:** OpenAI lets existing local and open-source apps use a plan through Codex, but doesn't say clearly whether new ones may.
- **Google AI:** Google allows automated use of Antigravity, but not for apps that only pass requests on to its models. This mod comes close to that, and some users of similar setups report that they were suspended from Antigravity.

The safest choices are a local model, because no company's account is involved, or an API key, which is what most companies want apps to use. There is no Gemini key here, because Google says its API is not for consumer use, nor for apps that people under 18 are likely to use. Check the terms of your service, also for your age: Claude, Google, OpenRouter and Ollama ask for 18 or older.

### Free models from OpenRouter

This is a good way to try the mod, but not as dependable as a plan or a model on your own computer.

- **How much:** 50 requests a day, enough for about 20 days in the game. If you ever buy credits for $10, it is 1,000 a day.
- **How good:** the mod asks for the best free model we know, GLM. It is nearly always overloaded, and then Flint takes its place, a small model made for programming. If neither answers, your backup storyteller stands in. When both are no longer free, OpenRouter picks another free model.
- **Who reads along:** the report on your colony goes to OpenRouter and the company that runs the model. The mod only allows companies that, according to OpenRouter, don't train their AI with it. The one behind Flint keeps it for up to 30 days.
- **Spending limit:** the sign-in page suggests a limit of $5 for the key. Keep it. Free models cost nothing, and a limit protects you if you ever have credits and choose a paid model by mistake.
- **Almost free:** with credits on OpenRouter you can choose **Newest DeepSeek Flash** under **Model**. By its price on 28 December 2026 a plan costs less than a cent, and it is not overloaded as easily.

To take the access away again, delete the key named "Unwritten" on OpenRouter's [page of keys](https://openrouter.ai/settings/keys). You can also make a key there yourself and click **Paste**.

### Set up a local model

It is free and private, but needs a good graphics card. We compared more than ten open models on the same saved colonies. The best one that leaves room for the game is a small version of **Muse Glimmer 1.5 30B**. Its stories are good, though not as good as those of a Claude plan, and now and then it gets a fact about your colony wrong.

| Memory of your graphics card | Take | Time for a plan |
|---|---|---|
| 16 GB or more | The file ending in `IQ3_XXS.gguf` (12.6 GB) | About 30 seconds |
| 12 GB | The file ending in `IQ2_XS.gguf` (11.0 GB), which makes more mistakes | About 50 seconds. We estimated this on a bigger card |
| Less | Another service from the list above. Models that fit are slow or get too much wrong | |

1. Install [Ollama](https://ollama.com/download). In its settings, set the **context length** to 32k.
2. Download the file from [Hugging Face](https://huggingface.co/ISTA-DASLab/Muse-Glimmer-1.5-30B-GSQ-RCO-GGUF/tree/main) into an empty folder.
3. In the same folder, make a text file called `muse.txt` with these lines. For the other file, change the name in the first line.

   ```
   FROM ./Muse-Glimmer-1.5-30B-GSQ-RCO-IQ3_XXS.gguf
   RENDERER glimmer-1.5
   PARSER glimmer
   PARAMETER temperature 1
   PARAMETER top_k 64
   PARAMETER top_p 0.95
   ```

4. Open a terminal in that folder and run `ollama create muse-small -f muse.txt`. After that you can delete the download, because Ollama keeps its own copy.
5. In the mod's settings, choose **Local model** and pick `muse-small` under **Model**. Leave the reasoning level on **Low**: in our tests, medium was no better.

The game, your mods and the model have to fit on the graphics card together. If they don't, a plan takes minutes instead of half a minute. Task Manager shows it under **Performance**, **GPU**: the dedicated memory is full. Then close other games and programs that use the graphics card, or take the smaller file.

Don't use `ollama pull` for this model. It then can't use the reasoning level, and takes 2 GB more of your graphics card.

#### Other local programs

The mod also finds these while they run with a model loaded, at the port they use by default: LM Studio Bionic, KoboldCpp, llama.cpp, Jan, TextGen, LocalAI and vLLM. Pick one under **Found on this computer**. If yours uses another port, or wants an API key as TabbyAPI does, type its address under **Address**, for example `http://localhost:5000/v1`. The key goes under **Advanced**.

- **Any program:** set the context length to 32,000 tokens or more.
- **KoboldCpp:** also raise **Default Gen Amt** to 8192, or longer answers are cut off.
- **Jan:** start its local API server first. The mod doesn't list models that Jan only passes on to an online service.

We have only tried Ollama with real models. The others are built from their documentation.

### Play

1. Pick [one of the six AI storytellers](#storytellers), for a new colony or on the storyteller screen of a running game.
2. On the same screen, pick the **difficulty** and a **backup storyteller** ([below](#difficulty-and-backup-storyteller)). You can change both at any time.
3. Play as usual. The AI makes a plan about once per in-game day, and sooner after big moments such as a death or the end of a fight.
4. Some letters let you choose. The price is on the choice: goods, or a prisoner you hand over. Some choices need a colonist with a certain skill. The last one is always free. If the story waits for something you should manage in time, an alert on the right shows it with the time left.
5. Now and then the storyteller comments on the colony, in one line at the top left: on a quiet day, for example, or when somebody is hurt or food runs low. That changes nothing in the game.
6. Your people can turn to the storyteller ([below](#prayers-and-rituals)).
7. Click **Story** at the bottom of the screen to see what the AI decided and why, the history of your colony, and what is coming up (hidden until you ask for spoilers). **Copy history** copies the history as text, to keep or share. **Write a chapter** lets your storyteller tell what happened since the last one, in about 500 words and only from what you saw yourself. After a very long time that is only the latest part. That sends one request, or two if you let it [check the facts](#settings-worth-knowing). **Save as book** puts all chapters into one text file and shows you where it is. **Plan now** asks for a new plan.

If the AI can't be reached or you hit your request limit, your backup storyteller stands in once the last plan has run out, and an alert tells you. The AI takes over again by itself, and tries at once when you close the mod's settings. You can also list [other AIs to try first](#other-ais-to-try-first).

### Storytellers

It is always the AI you chose in the settings, but with a different personality:

| Storyteller | What they want | What to expect |
|---|---|---|
| Large Language Muffalo | A fair story | Balanced. Or write a **personality of your own**: click **Personality** on the storyteller screen, and **Portrait** to give it your own picture (PNG or JPG) |
| Martha Mercy | You to feel at home | Guests, gifts and small worries. Few and weak big threats, and help when things go wrong |
| Selma Saga | A tale worth telling | Few events, linked into threads that build up to a climax. Old enemies come back |
| Jasper Jest | To laugh | Gifts with a catch, odd things at odd times, luck as absurd as the disasters |
| Viktor Valor | A worthy opponent | Many fights, most of them announced, and rewards for winning. No plagues, and he never strikes those who are down |
| Drusilla Dread | You to suffer | One misery on top of the other, aimed at what your colonists love, and big threats as often as allowed |

You can switch at any time. The new one plans within a few hours of the game, and decides then what stays of the old story. A personality changes how the AI plays, but not the limits below, so on the game's own difficulties even Drusilla can't send a raid every day.

### What the storyteller should know

Click **What the storyteller should know** in the **Story** tab to write down what always holds for this colony, in up to 1,000 characters: who your people are, or what should stay out of the story. For example: "We are exiled nobles. No insect attacks. Leave Ann's baby out of it."

It works with all six AI storytellers, is saved with the colony, and counts from the next plan on. Chapters, answers to prayers and custom events follow it too. You can change it at any time.

It is a request to the AI, not a switch, so now and then something can slip through. Your backup storyteller doesn't read it, and neither do quests, other mods and the game itself. It doesn't move the limits below.

### Prayers and rituals

To your colony, the storyteller is a higher being. They can beg, offer a deal, give thanks or defy it, in your own words if you like, and it answers in character. It owes you nothing: expect a price, a catch, a no, or to be ignored, except from the kind ones.

- **Prayer:** select your leader or a moral guide and click **Pray**, once a day. The answer comes with the next plan and costs no extra request. Without Ideology, every colonist can pray. A leader needs a few believers, so if you start alone, switch on **Everyone can pray** in the settings.
- **Ritual:** after a ritual that went well, such as a festival, a funeral or a speech, the storyteller listens for half a day. Open the letter to speak to it. The next plan then comes earlier, so this can cost an extra request.

A prayer doesn't move the limits below.

### What your storyteller remembers

How you speak to your storyteller, and what your colony does, can win them over or start a grudge. Each has their own values: put a harmless prisoner to death, and Drusilla is delighted while Martha and Viktor hold it against you. Viktor likes to be defied, Drusilla doesn't.

- **You see it** in one line, in the **Story** tab and when somebody prays, for example: Drusilla Dread holds a grudge against you: "You told me, rather rudely, that you do not kneel." A short message tells you when something wins them over, offends them or makes peace. If there is no line, they feel nothing in particular.
- **What it changes:** their tone, what they ask for a favour, whom they send, and the kind of trouble. It never brings more, earlier or stronger threats, or bigger gifts.
- **To make up,** apologise, give thanks, or do something they love. It also fades by itself: a fresh grudge is mostly gone after about a week, a bitter one can take a season or more.
- **If you switch,** the new storyteller starts without a grudge. The old one still remembers when you come back, as far as it hasn't faded.

Your own personality works too. Write what it loves and resents, or let the AI work it out from the rest.

### Difficulty and backup storyteller

These two decide how hard and how often threats come. The AI knows both. How far it leans away from what is normal depends on the storyteller, and on the story.

- **Difficulty** is the game's own. It sets how strong a normal threat is, and how many days the AI must leave between two big ones. Your own custom difficulty works too: its threat scale counts.
- **Backup storyteller** is any other storyteller, also from mods. It stands in when the AI is away, and its rhythm is the AI's reference. If it comes from a mod, the special rules its mod has for it count all the time. It is saved with the colony, and your last choice is the default for the next one. The mod reads three limits from it that the AI can't break:

| Backup storyteller | Usual rhythm of big threats | First one | Least time between two | Strongest event |
|---|---|---|---|---|
| Cassandra Classic (default) | 1 to 2 every 10.6 days | day 11 | 1.9 days | 130% of normal |
| Phoebe Chillax | 1 every 16 days | day 13 | 8 days | 130% |
| Randy Random | about 1 every 7 days, at random | day 1 | 1 day | 150% |

The difficulty can only make the time between two longer, never shorter. At least:

| Community builder | Adventure story | Strive to survive | Blood and dust | Losing is fun |
|---|---|---|---|---|
| 6 days | 5 days | 3 days | 1.9 days | 1.4 days |

What you choose in a letter may come on top of that.

### Settings worth knowing

The settings have three pages: **AI**, **Story** and **Advanced**.

| Setting | Default | What it does |
|---|---|---|
| Model | Newest Sonnet, or the free models with OpenRouter | Small models are faster and use less of your plan. Large ones tell better stories |
| Five-hour and weekly limit | | Bars that show how much of your plan is used, by everything you do with it. Only for Claude Code and Codex |
| Request limit | 40 per real hour | A plan usually takes one or two. With an API key, the tokens and the estimated cost so far are next to it ([below](#what-an-api-key-costs)) |
| Days between plans | 1 | Shorter reacts faster and costs more |
| The AI also decides | all on | Untick mental breaks, weather and so on to leave them to the game's dice |
| Everyone can pray to the storyteller | off | Not only the leader and the moral guides. Only with Ideology |
| Write to the storyteller directly | off | A **Talk** page in the Story tab, where you write to the AI as yourself. Every message is at least one request |
| Short remarks from the storyteller | on | At most one every 8 in-game hours, never during a fight. They are written together with each plan, so they cost no extra request, only about 2% more tokens |
| Reminders about your open quests | off | Every few days, whoever asked for a quest sends word, or you hear that time is running out. The quests themselves don't change. It costs no extra request, only about 100 tokens more in each. In a test with Claude Sonnet, four came in 10 days. A small local model often ignores it. Quests you dismissed, or that started by themselves without your say, are left alone |
| Your people talk about the story (RimTalk) | on | Only there if you use [RimTalk](https://github.com/jlibrary/RimTalk) or [EchoColony](https://github.com/CarlosNahuelcoy/EchoColony), and names the one you use. Your colonists' conversations can be about what you have already seen of the story: the letters, your answers, prayers, fights and feuds of the last three days, one or two sentences about before, and what an alert asks you to manage. Nothing planned or secret. It makes each of that mod's requests longer, by up to about 350 tokens in English |
| Check the facts in each chapter | off | A second request compares each new chapter with what really happened and corrects mistakes, such as a wrong name. If that does not work, the chapter stays as it was. In our test it found every mistake we had put in, also with a small local model |
| Which model does what (advanced) | all as planning | A model and a reasoning level for each job: planning (also used for chapters and their fact check) and correcting a plan. You can type any other model name |
| Custom events (advanced) | off | Only there with the add-on ([below](#custom-events-experimental-add-on)) |
| Look for unusual events (advanced) | on | The AI skips obvious ideas such as traders and visitors, and looks for events that fit your own people and neighbours. In a test, Claude Sonnet made clearly better plans this way but used about twice as many requests. Switched off, it will likely use fewer, and the story repeats itself more |
| Other AIs to try (advanced) | none | Who is asked when your AI makes no plan ([below](#other-ais-to-try-first)) |
| How much the AI is told (advanced) | | More detail gives a better picture and costs more |
| Ask me before each request (advanced) | on with a plan, otherwise off | You send every request yourself, from a letter, the alert on the right or the Story tab. A chapter needs no second click, but its fact check does. If you don't, your backup storyteller takes over once the last plan has run out |

### Other AIs to try first

A service can be overloaded, which happens often with free ones. Normally the next try then comes a few hours later in the game. If you don't want to wait, list other AIs under **Advanced > Other AIs to try**, with the **+** button. This is not the [backup storyteller](#difficulty-and-backup-storyteller), who still takes over when none of them makes a plan.

- They are asked from top to bottom. An entry can be another service, or the same one with another model, which helps with OpenRouter's free models. The arrow moves one up, the bin removes it. The next plan starts with your first AI again.
- The next one is asked whenever an AI gives no plan that can be used: overloaded, its own limit reached, no connection, too slow, not signed in, no key, or an unusable answer. It goes on where the last one stopped, with what was looked up so far.
- Only services on the list are asked. Each gets the same report on your colony, and may cost money.
- A plan still shows its risk before you add it, and switches on **Ask me before each request** for all of them unless you decided about that yourself. With it on, each AI needs a click of its own, and the letter says who would be asked.
- The request limit counts all of them together. If you pay for a service, its tokens and cost are shown below it.
- All of them share one time limit, so several slow ones don't add up. After a few that never answer, the mod stops and tries again later.
- The **Story** tab says which AI made the plan, and why the ones before it didn't.
- Chapters and custom events only use your first AI.

### Languages

The mod follows the language of your game: English, German, French, Spanish (Spain), Brazilian Portuguese, Polish, Russian, Japanese, Korean and Simplified Chinese. In any other language its windows are in English, but the AI writes its events in the language of your game.

The translations were made by AI, and no native speaker has checked them yet. If something reads wrong, please [correct it](#translate-the-mod) or [tell us](https://github.com/Sy101/unwritten/issues). The [custom events](#custom-events-experimental-add-on) add-on is in English only.

### What an API key costs

If you pay with a key, the settings and the **Story** tab show the tokens used so far and what they cost, for example "310,000 tokens so far, about $1.23 (estimate)". Point at it for the details and the day the count began.

- It covers every request to that service that got an answer, in all your colonies: plans, lookups, corrections, custom events, chapters, their fact checks and connection tests. Loading an older save doesn't lower it. Each service has its own amount.
- It is worked out from the tokens in each answer. Claude Code and OpenRouter report the amount themselves. For OpenAI, Qwen, Mistral and DeepSeek the mod uses the prices on their websites on 25 December 2026.
- For a model without a known price you see the tokens, but no amount.
- Requests that ended without an answer are missing, and discounts, free quotas, fees and taxes are not counted. Only your bill is exact.

### Custom events (experimental add-on)

**Unwritten: Custom Events** is a separate mod, in the folder `custom-events`. Unwritten is complete without it, and has no compiler and no way to run code from the AI.

**Know what it does before you turn it on:** it compiles and runs program code written by an AI on your computer, and it starts a second, hidden copy of RimWorld to test that code. It is experimental, and no check is perfect.

As a last resort, when neither the game's events nor the AI's own mix of building blocks can do what the story needs, the AI may write a new event as program code, 3 to 15 days ahead. The code may only use an approved part of the game: no files, internet or other programs. A hidden second copy of RimWorld then plays it through with a copy of your colony, and only what passes ever happens.

Each one takes several requests and memory for the second copy. The game is saved as "Before a custom event" just before one starts, except in commitment mode. If you load that save, the event won't come again. Only Claude has written real ones so far, and big modded colonies are not tested.

To install it, unpack `UnwrittenCustomEvents-<version>.zip` from the same [release](https://github.com/Sy101/unwritten/releases) as Unwritten into RimWorld's `Mods` folder, and turn it on below Unwritten in the mod list. If you build it yourself, run this too, and copy `custom-events/mod` there as `UnwrittenCustomEvents`:

```
dotnet build custom-events/compiler -c Release
dotnet build custom-events/src -c Release
```

Then switch it on under **Options > Mod options > Unwritten > Advanced**, where the add-on puts its part. A window reminds you of it once, after the welcome. There you also choose which model writes and which one fixes them (Opus, if you use Claude Code). Always build both mods from the same download.

Switch it on before you load a colony that has custom events: with the switch off, one that is going on ends. The two mods must be from the same version, otherwise the add-on stays off and says so.

You can add or remove it in a running colony. Without it, custom events that were planned or going on are dropped, and a question that is still open becomes an ordinary letter.

### Privacy

The AI service gets what you write for the storyteller and a report on your colony, and so does each of the [other AIs](#other-ais-to-try-first) you list, when it is asked: people with their past, health, moods and relationships, their personality from RimTalk if you use that mod, weapons, fights, factions, quests, your colonies and caravans, and recent events. With a local model, nothing leaves your computer, unless your AI program itself passes requests on to an online service.

If you use RimTalk or EchoColony, what you have already seen of the story also goes to the AI service you chose **in that mod**, with its requests. That can be another company than the one you chose here. Switch it off under **Story** in the settings.

API keys are kept as plain text in the mod's settings file, so don't share that file.

### Problems

| You see | Do this |
|---|---|
| "... was not found" | Click **Open install page** in the settings, install the program and sign in. If you already have it, enter its location under **Advanced** in the settings. It must be the real program, not a `.cmd` or `.ps1` script |
| "... is not signed in with a ... plan" | Click **Test the connection** in the settings, then **Copy command**, and follow the line below it. An API key does not count here: to pay with one, choose a service with an API key |
| "... is not signed in with a paid API key or cloud service" | To use your plan, choose **Claude Code (Claude plan)**. To pay with a key, click **Test the connection**, then **Copy command**, and follow the line below it. That can switch all of your Claude Code to paid use |
| "The sign-in did not work" | Click **Sign in with your browser** again. You have five minutes, and the settings must stay open meanwhile. If it still fails, click **Get a key**, copy it there, then click **Paste** |
| "OpenRouter said (429)" | The free models are overloaded, or your 50 requests for today are used up. Wait, or choose another model |
| "The request limit per ... is reached" | Wait, or raise the request limit |
| "... did not answer within ..." | Choose a smaller model or a lower reasoning level. For a local model, see also [whether it fits on the graphics card](#set-up-a-local-model) |
| "... read only part of the report" | Raise the context length in Ollama, LM Studio or whatever runs your model |
| "... said (402)" or "(429)", or that a limit is reached | A limit or your credit is used up. Wait, or top up at your AI service |
| "... said (500)", "(503)" or "(529)" | The service is overloaded. Try again later, or choose another model |
| "... said (401)" or "(403)" | The API key is wrong. Copy it again from the service's page, and paste it in the settings |
| "Could not reach ..." | Check your internet connection. For a local model, check that Ollama, LM Studio or whatever runs your model is running |
| It got worse with an update | [Go back to an older version](#go-back-to-an-older-version) |
| Anything else | Click **Copy problem report** in the **Story** tab, then **Report it on GitHub**, and paste it into a new [issue](https://github.com/Sy101/unwritten/issues). Everyone can read what you post there. It has the last request to the AI and its answer. API keys, your user name and the paths of your folders are left out, but your colony and spoilers are in it, so read it first. If the game itself shows errors, add your `Player.log` too (that one can contain your user name), from `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs` |

### Go back to an older version

Steam updates mods by itself and keeps no older version. So every version is also on the [Releases](https://github.com/Sy101/unwritten/releases) page.

1. Close the game, and copy your saves to a safe place. They are in `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Saves`.
2. Download `Unwritten-<version>.zip` from the older release. If you use the custom events add-on, take its file from the same release too.
3. If the folders `Unwritten` or `UnwrittenCustomEvents` are in RimWorld's `Mods` folder already, delete them. Then unpack the download there.
4. Start the game, and choose your AI again in the mod's settings, with your key if you use one. The game keeps separate settings for the copy from the Workshop.

**You can stay subscribed on the Workshop.** The mod list then shows Unwritten twice. The game uses the copy in the `Mods` folder, which Steam never changes. To get updates again, delete that folder: the game goes back to the copy from the Workshop, with the settings you had there.

**An older version can usually open a newer save,** but not every pair of versions is tested, so keep the copy from step 1. What the older version doesn't know is dropped, such as a planned event of a new kind, and the game can show red errors about it once. Versions up to 0.9.0 lose more of a newer save: the plans and the story's memory, the answers to open questions, and the moods and opinions from the story. So load a save from before the update there.

### Uninstalling

You can unsubscribe or switch the mod off at any time. If your last save is from version 0.9.0 or older, load and save the colony once with a newer version first: such a save logs red errors without the mod, and somebody who was praying in it stays broken. Your colony goes on with its **backup storyteller**, and letters stay as ordinary letters. What the AI had planned is gone, questions can't be answered any more, and the moods and opinions from its story end. The game warns about the missing mod when you load. If you put the mod back later, load an older save, or pick an AI storyteller again on the storyteller screen.

If your backup storyteller comes from a mod too, keep that one.

## How it works

The AI never touches the game itself. It gets text and answers with JSON, and the mod checks everything before it happens. The one exception is a separate mod, [custom events](#custom-events-experimental-add-on): there the AI writes code, which is checked and rehearsed first.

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

**Memory.** The history (the last 5,000 entries) is saved with the colony. The report holds only recent days, a short chronicle and the AI's own notes, so it doesn't keep growing. The AI can search the rest, and look up the whole file of any person.

| File in `src/` | Job |
|---|---|
| `GameMaster.cs` | When to plan, what is due, held rolls, memory, past threats, the backup storyteller. Most of what is saved |
| `Rhythm.cs` | Reads from a storyteller how often and how strong its threats come: the reference for the AI |
| `Personality.cs`, and `Storyteller.xml` in `mod/Defs/` | The storytellers' personalities, the window for your own, and the one for what the storyteller should know |
| `Attitude.cs` | How each storyteller feels about the colony, and why |
| `Portrait.cs` | Your own picture for that storyteller |
| `Conversation.cs` | One planning talk: report, lookups, plan, corrections |
| `Chapter.cs` | One chapter about the colony, when the player asks for it, its fact check, and the book of all chapters |
| `Gossip.cs` | Tells RimTalk and EchoColony what the player has seen of the story, for their conversations |
| `Briefing.cs` | Writes the report and answers lookups |
| `ActiveQuests.cs` | What the report and the lookups say about the quests that are offered or going on |
| `Defences.cs`, `Fights.cs` | How strong the colony is, and a record of each fight |
| `Character.cs` | One line about everybody for the report, and the whole file of one person for a lookup |
| `Protocol.cs` | The rules the AI gets, and the JSON schema of its answer |
| `Steps.cs`, `World.cs`, `Arrivals.cs`, `EventFields.cs`, `Choices.cs`, `If.cs`, `Newcomers.cs`, `Changes.cs`, `Feelings.cs`, `Theft.cs`, `Truces.cs`, `Conditions.cs`, `LetterLinks.cs` | The building blocks: a check and a run for each. `Arrivals.cs` is about who comes with an event, `EventFields.cs` about its trader, animal or leader, `Choices.cs` about prices and needs, `Newcomers.cs` about a person who comes to stay, `LetterLinks.cs` about whom a letter leads to. `Truces.cs` also keeps the raids away |
| `Catalog.cs` | Finds every event and quest, and which can happen now |
| `OtherMods.cs` | Lets the code of other mods work with our storyteller: the rules of a backup storyteller, and the strength of events that measure the colony themselves |
| `AlliedHelp.cs` | Allies who help in a fight |
| `Prayers.cs` | Prayers, rituals and writing to the storyteller, and its answers |
| `Remarks.cs` | The storyteller's short remarks between plans: which can be true, and when to say one |
| `Rolls.cs` | Hooks into the game's dice |
| `Recorder.cs` | Writes down what happens, and puts the AI's words on letters |
| `Service.cs`, `Programs.cs`, `WebAi.cs` | The AI services and how to ask them |
| `SignIn.cs` | Getting a key from OpenRouter through the browser |
| `Costs.cs`, `Spent.cs` | What a request cost, with the price list, and the total so far |
| `Phrase.cs` | One text the player reads: shown in their language, and in English to the AI and in the log |
| `Settings.cs`, `StoryTab.cs`, `StorytellerScreen.cs`, `Welcome.cs` | What the player sees |
| `ProblemReport.cs` | What the player can copy for a bug report |
| `Colony.cs`, `Text.cs` | Finding people and places by name, cleaning text, reading JSON safely |
| `WithoutMod.cs` | Saves everything of ours so that the game can load the colony without the mod |
| `AddOn.cs` | Where a separate mod can join in. Does nothing by itself |
| `SelfTest*.cs`, `RhythmTest.cs`, `Benchmark.cs` | The tests in the game (debug builds only) |
| `LongRun.cs`, `Autopilot.cs` | The long run: its records, and the colony with its automatic player (debug builds only) |

The add-on for custom events is a mod of its own in `custom-events/`:

| File in `custom-events/` | Job |
|---|---|
| `src/CustomEventsMod.cs` | Its settings, and how it joins Unwritten |
| `src/Workshop.cs` | From an idea to an event that runs. What is saved |
| `src/EventWriter.cs`, `src/EventProtocol.cs`, `src/EventReference.cs` | Having the code written: the talk, its rules, and what the game offers |
| `src/EventBuilder.cs`, `src/Allowed.cs`, `compiler/` | Compiling the code and checking what it may use |
| `src/Rehearsal.cs` | The hidden copy of the game |
| `src/StoryEvent.cs` | What the code builds on |
| `src/CustomTest.cs` | Its tests in the game (debug builds only) |

[HANDOFF.md](HANDOFF.md) has the reasons behind these choices, and what we learned about RimWorld 1.7.

## For modders

### Make your mod work with Unwritten

Mostly, you do nothing. The AI picks from what is loaded:

- **Events:** any `IncidentDef` with a base chance above 0, that another storyteller lists, that is a disease, or that has its own timing per biome (`mtbDaysByBiome`). For something soon, its `CanFireNow` must say yes. The AI sees its name, label, mod, whether it is a threat or a disease, and the first 90 characters of `letterText`, so make those say what it does.
- **Who comes:** if your event's worker builds on the game's `IncidentWorker_RaidEnemy`, `IncidentWorker_RaidFriendly` or `IncidentWorker_NeutralGroup`, the AI can choose the faction. It asks your `FactionCanBeGroupSource` first. An event whose own code sets `parms.faction` keeps doing that, and the AI can't choose.
- **Quests:** any `QuestScriptDef` the game may pick at random, or that is epic.
- **Weather and illnesses** are listed too, and the AI can look up **items**. Your **mental breaks and inspirations** work, but the AI mostly hears of them only when the game rolls one.
- **Incidents your mod starts itself** always go ahead, except a raid on the colony by a faction that has agreed to a truce. If they run through `IncidentWorker.TryExecute` or send a letter, the AI is told and plans around them.

Any other event with a base chance of 0 is left out, because its mod normally starts it.

### Add a storyteller

A personality is plain text in a `StorytellerDef`, so a mod needs no code for it. Copy one from [`Storyteller.xml`](mod/Defs/Storyteller.xml), with `ParentName="UnwrittenStoryteller"`, make your mod load after Unwritten, and change the `defName`, the name, the description, the two portraits and the text, which may have up to 1,500 characters. Say what the storyteller sends, how it leans on threats, what it does with a struggling and a thriving colony, what it loves and resents in people, and how it sounds.

### Translate the mod

You only need a text editor. The texts are in `mod/Languages`, one folder per language, named like the game's own (`German`, `Italian`, `Turkish`).

- **To correct one:** change the text in `Keyed/Unwritten.xml`. The storytellers and the few other texts of the game's own kind are in `DefInjected`. The comment above each text is the English it was made from.
- **To add one:** copy the folder of a language you know, name it after yours, and translate the texts. Leave the comments as they are.

Keep `{0}`, `{1}` and `\n`: the mod fills in names and numbers there. It can't change their endings, so "Requests used: {0}" is easier than "{0} requests used". Restart the game to see your work. `dotnet run --project tests` finds missing texts, lost placeholders and English that has changed since. `./test.ps1 -Languages` opens every window in every language and says which texts don't fit. Then open a pull request, or put the files into an [issue](https://github.com/Sy101/unwritten/issues).

### Add building blocks

There is no stable API for adding building blocks from another mod. Add them here, as below. (`AddOn.cs` is only for our own add-on, and may change at any time.)

### Build

You need the .NET 10 SDK, RimWorld 1.7 and Harmony. The result goes to `mod/Assemblies`.

```
dotnet build src -c Release "-p:RimWorldDir=D:\Games\RimWorld" "-p:HarmonyDir=D:\path\to\Harmony\1.7\Assemblies"
```

Leave out both options if you use Steam's default folder. `HarmonyDir` is only needed if Harmony is not in the Steam Workshop folder next to the game.

### Test

| Command | What it does |
|---|---|
| `dotnet run --project tests` | Seconds, without the game: talking to AI services, reading answers, and what custom events may do. Build both mods first |
| `./test.ps1` | About a minute, in the real game with a fake AI and its own save folder. Unwritten alone, without the add-on |
| `./test.ps1 -Only Theft,Truces` | About 40 seconds: only the parts you name ([below](#parts-of-the-test-in-the-game)). Needs only Harmony |
| `./test.ps1 -Custom` | About five minutes: a custom event from idea to event, with real rehearsals. Then the same colony without the add-on, and with it again. At last a colony without Unwritten itself, and with it again |
| `./test.ps1 -Languages` | About a minute: every window in every language, with screenshots, and which texts don't fit. The first one does it too, without the screenshots |
| `./test.ps1 -Live` | A few days with the real Claude Code. Uses your plan. Add `-Service codex -Model gpt-6.2-sol` for another plan (`codex` or `antigravity`), also with `-Long` |
| `./test.ps1 -Long` | A developed colony plays 30 days by itself with the real Claude Code. Uses your plan. Add `-Fake` for a free run with a fake AI |
| `dotnet run --project tests -- ask claude haiku low report.txt` | Sends one saved report to a real service and prints the answer. Set `UNWRITTEN_PERSONALITY` to a name such as `Unwritten_Martha` to ask as that storyteller. `./test.ps1` leaves reports in `%TEMP%\unwritten-test\<your checkout>\test\fake\prompt-*.txt`. An API key goes in `UNWRITTEN_KEY` |

Several `./test.ps1` can run at once, up to three games at a time. Just start them in separate terminals. They wait while you play the game yourself.

#### Parts of the test in the game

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
| Plans, notes and history, more than one colony | `PlansAndMemory`, `TwoColonies` |
| Prayers and rituals | `PrayersTest` |
| What the storyteller remembers of how the colony treats it | `Attitudes` |
| The fact check of a chapter, saving the book | `CheckedChapters` |
| What the storyteller should know | `WhatToKnow` |
| Pacing and the backup storyteller | `RhythmAndBackup` |
| AI services with a key or an address | `WebService` |
| Which AI is asked when the first one fails | `OtherAis`, and `SettingsTest` for its list in the settings |
| The problem report, and where to post it | `ReportWindow`, `WebService` |
| The limit box, model names and saving in the settings, the two free choices, signing in to OpenRouter | `SettingsTest` |
| Finding and choosing AI programs on this computer | `LocalPrograms` |
| Events of other mods, errors while a report is made | `OddEvents`, `BrokenReports` |
| Texts and windows | `EveryLanguage` |
| Asking and correcting the AI, choosing another service and signing in to Claude Code, the welcome window, request limits, held rolls, the stand-in when the AI fails, writing a chapter, saving plans and memory | none: only the full `./test.ps1` tests these |

If Windows blocks the script, use `powershell -ExecutionPolicy Bypass -File test.ps1`. It needs Harmony and [Leo - Events](https://steamcommunity.com/sharedfiles/filedetails/?id=3730168769) from the Steam Workshop. It takes `-RimWorldDir` and links `Mods\Unwritten` and `Mods\UnwrittenCustomEvents` to your checkout for your own game. Folders you copied there yourself are left alone.

### Add something

**A building block** (something new the AI can do):
1. Add a line to `Blocks` in `Steps.cs` with a check and a run. The check calls `check.Fail(...)` with a message that tells the AI how to fix it. The run returns `Done`, `Later` (tried again every hour, for about half a day) or `Failed`.
2. Describe it under "Steps" in `Protocol.Rules`.
3. Add its name to the `do` list in `Protocol.Schema`, and any new field too.
4. If it can turn out to be impossible later, add it to the `if_not` line in `CheckList` and to the sentences about `if_not` in `Protocol.Rules`.
5. Test it in `EveryBlock` in `SelfTest.cs`.

**A dice roll:** add it to `Kinds` in `Rolls.cs`, with a Harmony patch that calls `Hold`. It needs a building block with the same name, which runs when the AI lets it happen.

**An AI service:** if it speaks OpenAI's chat completions, add one entry in `Service.cs` and the prices of its models in `Costs.cs`. A program on the player's computer also needs its arguments and an answer reader in `Programs.cs`.

**Something the AI should know:** add a `Part` in `Briefing.Write`. For details it can ask for, add a kind to `Briefing.Lookup` and to both halves of `Protocol.cs`.

### Rules to keep

- Never wait for the AI on the game thread.
- Never trust an answer: check every name, number and type. Read JSON with the `Json` helpers and pass outside text through `Text.Clean`.
- Check again when a step runs. The colony may have changed since the plan was made.
- One broken event or hook must never stop the others or the game.
- What the player reads is a `Phrase` with a text in `mod/Languages/English`. What the AI reads, what is saved and what is compared stays English.
- Hard-code no events, so other mods' events keep working.
- Rules and schema together must stay under 31,000 characters, with every quotation mark counted twice, or they don't fit on a Windows command line. The offline tests check it.

Pull requests are welcome. Write comments only as [AGENTS.md](AGENTS.md#comments) says. Test what your change can affect, as [AGENTS.md](AGENTS.md#tests) says. The full suite is rarely needed.

## Legal

The code, texts and pictures of this mod are under the [MIT licence](LICENSE): do what you like with them, but keep the licence with your copy, including the line that names this mod and links to it. That goes for forks and for mods that take over larger parts. If you publish one, please also name Unwritten and link to it in your mod's description. It comes without any warranty, and you use it at your own risk. The licence covers only what is ours, not what belongs to RimWorld, such as the screenshot in `design/colony.png`. The storytellers' portraits were made with AI. RimWorld's own [licence](https://rimworldgame.com/eula/) says that mods must be free.

The add-on for custom events comes with Microsoft's Roslyn, which has its own MIT licence next to it.

This is a hobby project. It is not affiliated with or endorsed by Anthropic, OpenAI, Google or any other AI company. You use your own account or key, and are responsible for its terms and costs.

Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
