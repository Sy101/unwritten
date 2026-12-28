# Rules for AI agents

These hold for every agent and every change in this repository. README.md says how the code is [laid out](README.md#how-it-works), and how to [build and test](README.md#for-modders) it. Why it is that way is in [HANDOFF.md](HANDOFF.md).

## Comments

Write no comment by default. Add one only if a careful reader who knows C# and has the code in front of them would otherwise misunderstand it or break it.

Worth a comment:
- behaviour of the game, another mod or an outside service that the code has to work around and doesn't show
- an order, limit or odd-looking line that must stay as it is, and why
- a security, privacy, cost or thread reason that the code doesn't show
- the source of a number or format that was looked up somewhere
- a known limit, as `shortcut: <the limit>, <when to change it>`

Never write:
- what the next line, method, class or field does, or a name said again in other words
- section banners, numbered steps, or labels above a group of lines
- what changed, what the code used to do, or why you changed it: that belongs in the pull request
- commented-out code, or notes to the user or the reviewer
- why you could't achieve a certain optimization or implementation (unless you provided an actual proof)

If code needs a comment to say what it does, use a better name instead. Keep a comment to one short line. When you change code, delete or correct the comments it makes wrong, and don't add comments to code you didn't change.

## Tests

Test only what your change can realistically affect. Think about what could break, run what would show it, and stop there. This also goes for reviewing and merging: a run that somebody already made on the same code counts, so don't repeat it.

| Your change | Run |
|---|---|
| Documents, comments, pictures, scripts the mod doesn't use | nothing |
| Any code or text of the mod | `dotnet build custom-events/compiler -c Release` and `dotnet build custom-events/src -c Release`, which build both mods, then `dotnet run --project tests` (seconds) |
| What happens in the game | also `./test.ps1 -Only <parts>` with the [parts](README.md#parts-of-the-test-in-the-game) that cover it, usually one or two |
| The add-on, `AddOn.cs`, or what is saved | also `./test.ps1 -Custom` |
| Something nearly everything depends on, such as `GameMaster.cs`, or the shared code that runs every step, or something no part covers | the full `./test.ps1`, once, at the end |

- If a check fails that your change can't have caused, run that part once more. If it still fails, say so in the pull request and go on. Don't repeat the whole suite for it.
- **Only when the user asks for it:** `-Long`, `-Live`, `-Compare`, `-Mods`, `-Bench`, and anything else that takes more than a few minutes or asks a real AI. If you think one is needed, say why and let the user decide.
- A test with a real AI uses the user's Claude plan with Sonnet or Haiku (`-Service claude -Model sonnet` or `haiku`), and as few requests as answer the question. Never use a local model unless the user names it: it slows down the whole computer. The same goes for other services.
- Say in the pull request what you ran, and what you left out.

## Code

Leave nothing behind that is no longer used: methods, parameters, fields, settings, usings, files, or handling for cases that can't happen. Other mods and damaged saves cause many cases the plain game never has, so those guards stay.
