using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Web;

namespace Unwritten;

// Checked on 28 December 2026: https://openrouter.ai/docs/guides/overview/auth/oauth
public static class SignIn
{
    public const string Site = "https://openrouter.ai";
    public const int DollarLimit = 5; // Only suggested: the player can change it on the page.

    // "open" is called at once, on the thread of the caller. The rest never needs that thread, because the game can stand still while the player is in the browser.
    public static async Task<(string key, Phrase problem)> Start(string site, Action<string> open, string done, string failed, TimeSpan time, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(time);
        using var listener = new TcpListener(IPAddress.Loopback, 0); // Not HttpListener: on Windows that opens the port to the whole network.
        try
        {
            string verifier = Secret(), state = Secret(), challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            listener.Start();
            string callback = $"http://localhost:{((IPEndPoint)listener.LocalEndpoint).Port}/callback";
            open($"{site}/auth?callback_url={Uri.EscapeDataString(callback)}&code_challenge={challenge}&code_challenge_method=S256&state={state}&key_label=Unwritten&limit={DollarLimit}");
            var result = new TaskCompletionSource<(string, Phrase)>(TaskCreationOptions.RunContinuationsAsynchronously);
            int answered = 0;
            _ = Accept();
            return await result.Task.WaitAsync(limit.Token).ConfigureAwait(false);

            async Task Accept()
            {
                try
                {
                    // Side by side, because browsers also open connections that they never use.
                    while (true)
                        try { _ = Serve(await listener.AcceptTcpClientAsync(limit.Token).ConfigureAwait(false)); }
                        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset) { } // Somebody else's connection, broken off before it was taken.
                }
                catch (Exception e) { result.TrySetException(e); }
            }

            async Task Serve(TcpClient client)
            {
                using (client)
                    try
                    {
                        var stream = client.GetStream();
                        var query = await Asked(stream, limit.Token).ConfigureAwait(false);
                        // Any website can call this address, so a wrong answer must not end the sign-in either.
                        if (query["state"] != state || query["code"] is not { Length: > 0 } code || Interlocked.Exchange(ref answered, 1) == 1) { await Show(stream, "400 Bad Request", failed, limit.Token).ConfigureAwait(false); return; }
                        (string key, Phrase problem) got;
                        try { got = await Exchange(site, code, verifier, limit.Token).ConfigureAwait(false); }
                        catch (Exception e) when (!limit.IsCancellationRequested) { got = (null, Failed(e)); }
                        try { await Show(stream, "200 OK", got.key == null ? failed : done, limit.Token).ConfigureAwait(false); }
                        finally { result.TrySetResult(got); }
                    }
                    catch (Exception) { } // The browser is gone.
            }
        }
        catch (Exception) when (limit.IsCancellationRequested) { return (null, Programs.TimedOut("OpenRouter", time, cancel)); }
        catch (Exception e) { return (null, Failed(e)); }
        finally { limit.Cancel(); }
    }

    private static async Task<System.Collections.Specialized.NameValueCollection> Asked(NetworkStream stream, CancellationToken cancel)
    {
        var bytes = new byte[16384];
        int length = 0;
        while (length < bytes.Length && bytes.AsSpan(0, length).IndexOf("\r\n\r\n"u8) < 0 && await stream.ReadAsync(bytes.AsMemory(length), cancel).ConfigureAwait(false) is > 0 and var more) length += more;
        string[] first = Encoding.ASCII.GetString(bytes, 0, length).Split("\r\n")[0].Split(' ');
        return HttpUtility.ParseQueryString(first is ["GET", var target, ..] && target.StartsWith("/callback?") ? target["/callback?".Length..] : "");
    }

    private static async Task<(string key, Phrase problem)> Exchange(string site, string code, string verifier, CancellationToken cancel)
    {
        var body = new JsonObject { ["code"] = code, ["code_verifier"] = verifier, ["code_challenge_method"] = "S256" };
        using var response = await WebAi.Http.PostAsync(site + "/api/v1/auth/keys", JsonContent.Create(body), cancel).ConfigureAwait(false);
        string text = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        if (response.IsSuccessStatusCode && Json.Parse<JsonObject>(text)?.Str("key") is { } key && WebAi.CanBeKey(key)) return (key, null);
        return (null, new("Unwritten.WebServiceSaid", "OpenRouter", $"{(int)response.StatusCode}", Text.Clean(WebAi.ErrorIn(text) is { Length: > 0 } why ? why : response.ReasonPhrase ?? "", 200)));
    }

    private static async Task Show(NetworkStream stream, string status, string text, CancellationToken cancel)
    {
        byte[] page = Encoding.UTF8.GetBytes($$"""<!doctype html><title>Unwritten</title><style>:root{color-scheme:light dark}body{font:20px/1.5 sans-serif;max-width:32em;margin:20vh auto;padding:0 1em}</style><p>{{WebUtility.HtmlEncode(text)}}""");
        byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {page.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync((byte[])[.. head, .. page], cancel).ConfigureAwait(false);
    }

    private static Phrase Failed(Exception e) => new("Unwritten.SignInFailed", Text.Clean(e.Message, 200));

    private static string Secret() => RandomNumberGenerator.GetHexString(64, lowercase: true);
}
