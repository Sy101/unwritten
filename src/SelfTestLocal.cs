#if DEBUG
using System.Diagnostics;
using System.Net;
using System.Text;

namespace Unwritten;

public partial class SelfTest
{
    private static HttpListener FakeProgramAt(string answer, List<string> asked, out string address)
    {
        address = $"http://localhost:{FreePort()}/v1";
        var server = new HttpListener();
        server.Prefixes.Add(address + "/");
        server.Start();
        Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var context = await server.GetContextAsync();
                    lock (asked) asked.Add(context.Request.HttpMethod + " " + context.Request.Url.AbsolutePath);
                    if (answer != null) context.Response.Close(Encoding.UTF8.GetBytes(answer), false);
                }
            }
            catch (Exception) { } // The server was stopped.
        });
        return server;
    }

    private static IEnumerable UntilFound()
    {
        for (var clock = Stopwatch.StartNew(); OurMod.here is not { Count: > 0 } && clock.Elapsed.TotalSeconds < 15;) yield return 0;
        yield return Frames(3);
    }

    private static IEnumerable LocalPrograms()
    {
        var before = (Set.service, Set.model, Set.address, Set.serviceChosen, Set.correctionModel);
        var asked = new List<string>();
        using var kobold = FakeProgramAt("""{"object":"list","data":[{"id":"koboldcpp/Muse-Glimmer-1.5","object":"model","owned_by":"koboldcpp"}]}""", asked, out string koboldAt);
        using var llama = FakeProgramAt("""{"object":"list","data":[{"id":"C:\\new\\Muse Glimmer (Q3).gguf","object":"model","owned_by":"llamacpp"},{"id":"C:\\new\\Qwen.gguf","object":"model","owned_by":"llamacpp"}]}""", asked, out string llamaAt);
        using var website = FakeProgramAt("<html><title>My website</title></html>", asked, out string websiteAt);
        using var silent = FakeProgramAt(null, asked, out string silentAt);
        UnwrittenMod.LookAt = [(koboldAt, "KoboldCpp"), (llamaAt, "LocalAI"), (websiteAt, "vLLM"), (silentAt, "TextGen")];
        (Set.service, Set.model, Set.address, Set.serviceChosen) = ("claude", "sonnet", Service.LocalAddress, false);
        OurMod.here = null;

        var welcome = new Dialog_Welcome();
        Find.WindowStack.Add(welcome);
        yield return Frames(2);
        long slowest = 0;
        for (var clock = Stopwatch.StartNew(); OurMod.here is not { Count: > 0 } && clock.Elapsed.TotalSeconds < 15;)
        {
            var one = Stopwatch.StartNew();
            OurMod.LookAround(Set);
            slowest = Math.Max(slowest, one.ElapsedMilliseconds);
            yield return 0;
        }
        Check(slowest < 20, $"looking for them never keeps the game waiting: {slowest} ms");
        Check(OurMod.here != null && OurMod.HereNames == "KoboldCpp, llama.cpp", "programs with a model are found, others at the same ports are not: " + OurMod.here?.Count);
        Check(Set.Untouched && Dialog_Welcome.Status(Set).Contains("KoboldCpp, llama.cpp"), "they are named, but none is chosen for the player: " + Dialog_Welcome.Status(Set));
        yield return Shot("welcome-found", 5);
        welcome.Close(false);
        lock (asked) Check(asked.Count > 0 && asked.All(each => each == "GET /v1/models"), "until then they are only asked for their models: " + string.Join(", ", asked.Distinct()));

        ShowSettings();
        yield return UntilFound();
        yield return Shot("settings-found", 5);
        Set.correctionModel = "haiku";
        Set.Use(OurMod.here[0]);
        yield return Shot("settings-kobold", 5);
        Check(Set is { service: "local", Model: "koboldcpp/Muse-Glimmer-1.5", Missing: null, correctionModel: "" } && Set.address == koboldAt && OurMod.height <= 528, $"the one the player picks is used, with its only model: {Set.address} {Set.Model} {OurMod.height:0}");
        Set.Use(OurMod.here[1]);
        yield return Shot("settings-llama", 5);
        Check(Set.address == llamaAt && Set.Model == "" && Set.Missing != null, "with several models the player still picks one");
        Check(OurMod.NeedsAdvice(Set), "and is told which one we recommend");
        Set.model = @"C:\new\Muse Glimmer (Q3).gguf";
        yield return Shot("settings-llama-model", 5);
        Set.Write();
        Check(Set.Missing == null && SavedSettings().Model == Set.model, "a model that is called by its file can be used, also after a restart: " + SavedSettings().Model);
        CloseSettings();
        Check(OurMod.here == null && FieldOf("looked", OurMod) == null, "each time the settings are opened, the programs are looked for again");
        ShowSettings();
        Set.address = Service.KoboldAddress;
        yield return Shot("settings-kobold-limits", 5);
        CloseSettings();

        SetField("lookAgain", OurMod, 0f);
        (Set.service, Set.model, Set.address, Set.serviceChosen) = ("claude", "sonnet", Service.LocalAddress, false);
        SetField("looked", OurMod, Task.FromResult(new List<Found> { new(koboldAt, "a", "KoboldCpp"), new(Service.LmStudioAddress, "b", "LM Studio") }));
        OurMod.LookAround(Set);
        Check(Set is { service: "local", model: "b", address: Service.LmStudioAddress }, $"only LM Studio and Ollama are chosen by themselves, also beside others: {Set.address}");
        ShowSettings();
        yield return Shot("settings-taken", 5);
        bool advised = OurMod.NeedsAdvice(Set);
        CloseSettings();
        SetField("takenModel", OurMod, null);
        Check(advised && !OurMod.NeedsAdvice(Set), "the mod recommends a better model than one it chose by itself, but not than one the player picked");
        (Set.service, Set.model, Set.address, Set.serviceChosen) = ("claude", "sonnet", Service.LocalAddress, false);
        SetField("lookAgain", OurMod, 0f);
        SetField("looked", OurMod, Task.FromResult(new List<Found> { new(Service.LocalAddress, "muse-small:latest", "Ollama") }));
        OurMod.LookAround(Set);
        Check(Set.Model == "muse-small:latest" && !OurMod.NeedsAdvice(Set), "nor if it is the recommended one");

        UnwrittenMod.LookAt = [];
        OurMod.here = null;
        (Set.service, Set.model, Set.address, Set.serviceChosen, Set.correctionModel) = before;
        Set.Write();
    }
}
#endif
