using System.Runtime.InteropServices;
using HttpClient = Windows.Web.Http.HttpClient;
using HttpCompletionOption = Windows.Web.Http.HttpCompletionOption;
using HttpResponseMessage = Windows.Web.Http.HttpResponseMessage;
using Windows.Web.Http.Filters;

namespace Ayumu_Yumeji.GUI;

internal static partial class Web
{
    private static readonly HttpClient Client = MakeClient();

    private static HttpClient MakeClient()
    {
        var client = new HttpClient(new HttpBaseProtocolFilter { AllowUI = false });
        client.DefaultRequestHeaders.UserAgent.ParseAdd(Agent);
        return client;
    }

    private static Task<HttpResponseMessage> Ask(string address, CancellationToken cancel) =>
        Client.GetAsync(new Uri(address), HttpCompletionOption.ResponseHeadersRead).AsTask(cancel);

    private static async Task<Stream> Body(HttpResponseMessage answer, CancellationToken cancel) =>
        (await answer.Content.ReadAsInputStreamAsync().AsTask(cancel)).AsStreamForRead(0);

    private static bool IsOffline(Exception error) => error is COMException or IOException;
}
