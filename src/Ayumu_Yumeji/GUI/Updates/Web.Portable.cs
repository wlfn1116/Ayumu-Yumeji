using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal static partial class Web
{
    private static readonly string[] OpenSsl = ["libssl.so.3", "libssl.so.1.1", "libssl.so.1.0.2", "libssl.so.1.0.0", "libssl.so.10"];
    private static readonly HttpClient Client = MakeClient();

    private static HttpClient MakeClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(Agent);
        return client;
    }

    private static Task<HttpResponseMessage> Ask(string address, CancellationToken cancel)
    {
        // Without this library .NET ends the whole program at the first secure connection.
        if (OperatingSystem.IsLinux() && !Array.Exists(OpenSsl, name => NativeLibrary.TryLoad(name, out _)))
            throw new DllNotFoundException("OpenSSL isn't installed.");
        return Client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancel);
    }

    private static Task<Stream> Body(HttpResponseMessage answer, CancellationToken cancel) => answer.Content.ReadAsStreamAsync(cancel);

    private static bool IsOffline(Exception error) => error is HttpRequestException or IOException;
}
