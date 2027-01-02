namespace Unwritten;

public sealed record Found(string Address, string Model, string Program);

public sealed record Service(string Id, Phrase Name, Phrase Uses, string Program, string Url, string DefaultModel, (string id, Phrase label)[] Models)
{
    public Phrase Label => new("Unwritten.ServiceLabel", Name, Uses);
    public Phrase NameOf(string model) => Models.FirstOrDefault(each => each.id == model).label ?? (Path.IsPathRooted(model) || model.EndsWith(".gguf") ? Path.GetFileName(model) : model);
    public bool Local => Url == "";
    public bool OnPlan => Program != null && Id != "claude-key";
    public bool Paid => !OnPlan && !Local;
    public const string FreeModels = "openrouter/free"; // OpenRouter's own name for any free model. WebAi asks for better ones first.
    public const string LocalAddress = "http://localhost:11434/v1";
    public const string LmStudioAddress = "http://localhost:1234/v1", LmStudioPage = "https://lmstudio.ai/download", KoboldAddress = "http://localhost:5001/v1";
    public const string LocalGuide = "https://github.com/Sy101/unwritten#set-up-a-local-model";

    // Checked on 28 December 2026 in each program's own documentation or code. llama.cpp used 8080 before, and still does in its container.
    public static readonly (string address, string program)[] Places =
    [
        (LocalAddress, "Ollama"), (LmStudioAddress, "LM Studio"), ("http://localhost:1235/v1", "LM Studio Bionic"), ("http://localhost:9931/v1", "llama.cpp"), ("http://localhost:8080/v1", "LocalAI"),
        ("http://localhost:8000/v1", "vLLM"), ("http://localhost:5000/v1", "TextGen"), (KoboldAddress, "KoboldCpp"), ("http://localhost:1337/v1", "Jan"),
    ];

    // What these programs put into "owned_by". The others write nothing there that tells them apart.
    private static readonly Dictionary<string, string> Makers = new() { ["llamacpp"] = "llama.cpp", ["koboldcpp"] = "KoboldCpp", ["vllm"] = "vLLM", ["tabbyAPI"] = "TabbyAPI" };

    private static Phrase Newest(string model) => new("Unwritten.NewestModel", model);

    private static readonly (string id, Phrase label)[] ClaudeModels =
    [
        ("haiku", Newest("Haiku")), ("sonnet", Newest("Sonnet")), ("opus", Newest("Opus")), ("fable", Newest("Fable")),
        ("claude-haiku-5-5", "Haiku 5.5"), ("claude-sonnet-5-6", "Sonnet 5.6"), ("claude-sonnet-5-5", "Sonnet 5.5"),
        ("claude-opus-5-6", "Opus 5.6"), ("claude-opus-5-5", "Opus 5.5"), ("claude-fable-5-2", "Fable 5.2"),
    ];

    // From cheap to capable. Checked against each service's documentation on 24 December 2026.
    public static readonly Service[] All =
    [
        new("claude", "Claude Code", new("Unwritten.Uses.ClaudePlan"), "claude", null, "sonnet", ClaudeModels),
        new("codex", "Codex", new("Unwritten.Uses.ChatGptPlan"), "codex", null, "gpt-6.2-sol",
            [("gpt-6-luna", "GPT-6 Luna"), ("gpt-6.1-terra", "GPT-6.1 Terra"), ("gpt-6.2-sol", "GPT-6.2 Sol"), ("gpt-6.3-astra", "GPT-6.3 Astra")]),
        new("antigravity", "Antigravity", new("Unwritten.Uses.GooglePlan"), "agy", null, "gemini-helium",
            [("gemini-helium", "Gemini Helium"), ("gemini-4-hydrogen", "Gemini 4 Hydrogen"), ("gemini-4-neon", "Gemini 4 Neon"), ("gemini-4-carbon", "Gemini 4 Carbon")]),
        new("local", new("Unwritten.LocalModel"), new("Unwritten.Uses.Local"), null, "", "", []),
        // Its own entry, so that nobody with a plan pays for a key by accident.
        new("claude-key", "Claude Code", new("Unwritten.Uses.PaidKey"), "claude", null, "sonnet", ClaudeModels),
        new("openai", "OpenAI", new("Unwritten.Uses.Key"), null, "https://api.openai.com/v1", "gpt-6.2-sol",
            [("gpt-6-luna", "GPT-6 Luna"), ("gpt-6.2-sol", "GPT-6.2 Sol"), ("gpt-6.3-astra", "GPT-6.3 Astra")]),
        new("qwen", "Qwen", new("Unwritten.Uses.KeySingapore"), null, "https://dashscope-intl.aliyuncs.com/compatible-mode/v1", "qwen4-max",
            [("qwen3.8-flash", "Qwen 3.8 Flash"), ("qwen3.7-plus", "Qwen 3.7 Plus"), ("qwen4-max", "Qwen 4 Max")]),
        new("mistral", "Mistral", new("Unwritten.Uses.Key"), null, "https://api.mistral.ai/v1", "mistral-large-4-0",
            [("mistral-5-nano", "Mistral 5 Nano"), ("mistral-small-latest", Newest("Mistral Small")), ("mistral-large-4-0", "Mistral Large 4")]),
        new("deepseek", "DeepSeek", new("Unwritten.Uses.Key"), null, "https://api.deepseek.com", "deepseek-flash",
            [("deepseek-flash", "DeepSeek Flash"), ("deepseek-v4-pro", "DeepSeek V4 Pro")]),
        new("openrouter", "OpenRouter", new("Unwritten.Uses.FreeOrKey"), null, "https://openrouter.ai/api/v1", FreeModels,
        [
            (FreeModels, new("Unwritten.FreeModels")),
            ("~openai/gpt-sol-latest", Newest("GPT Sol")), ("~anthropic/claude-sonnet-latest", Newest("Claude Sonnet")), ("~google/gemini-helium-latest", Newest("Gemini Helium")),
            ("~deepseek/deepseek-flash-latest", Newest("DeepSeek Flash")), ("~x-ai/grok-latest", Newest("Grok")), ("qwen/qwen4-max", "Qwen 4 Max"), ("mistralai/mistral-large-4-0", "Mistral Large 4"),
        ]),
    ];

    // Checked on 25 December 2026.
    public string Page => Id switch
    {
        "claude" or "claude-key" => "https://code.claude.com/docs/en/terminal-guide",
        "codex" => "https://learn.chatgpt.com/docs/codex/cli",
        "antigravity" => "https://antigravity.google/docs/getting-started/?tab=cli",
        "local" => "https://ollama.com/download",
        "openai" => "https://platform.openai.com/api-keys",
        "qwen" => "https://modelstudio.console.alibabacloud.com/ap-southeast-1/settings/api-key",
        "mistral" => "https://console.mistral.ai/api-keys",
        "deepseek" => "https://platform.deepseek.com/api_keys",
        "openrouter" => "https://openrouter.ai/settings/keys",
        _ => null,
    };

    // The player reads this before choosing a plan. Checked against each company's terms on 26 December 2026.
    public Phrase Risk => OnPlan ? new($"Unwritten.Risk.{Id}") : null;

    public static async Task<List<Found>> OnThisComputer(IEnumerable<(string address, string program)> places)
    {
        var found = new List<Found>();
        foreach (var (address, program, asked) in places.Select(place => (place.address, place.program, WebAi.Listed(place.address, ""))).ToList())
        {
            var models = (await asked).Where(IsModelHere).ToList();
            if (models.Count > 0) found.Add(new Found(address, models.Count == 1 ? models[0].Str("id") : "", Makers.GetValueOrDefault(models[0].Str("owned_by"), program)));
        }
        return found;
    }

    // Many other programs use the same ports, and some of them answer with lists of their own.
    private static bool IsModelHere(JsonObject listed)
    {
        string name = listed.Str("id");
        // Embedding models can't write, and Ollama's cloud models run on its own servers, so the player has to pick those. KoboldCpp says "inactive" while no model is loaded.
        return listed.Str("object") == "model" && name is not ("" or "inactive") && !name.Contains("embed", StringComparison.OrdinalIgnoreCase) && !name.EndsWith("cloud", StringComparison.OrdinalIgnoreCase);
    }

    public static Service Get(string id) => All.FirstOrDefault(each => each.Id == id) ?? All[0];
}
