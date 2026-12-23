using System.Net;

namespace Ayumu_Yumeji.GUI;

internal static partial class Web
{
    private const string Agent = "Ayumu-Yumeji";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    public static byte[]? Read(string address, CancellationToken cancel, Action<int, int>? progress = null)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        waiting.CancelAfter(Patience);
        try { return Read(address, waiting, progress).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new TimeoutException("GitHub doesn't answer."); }
        catch (Exception ex) when (IsOffline(ex)) { throw new IOException("There is no connection to GitHub.", ex); }
    }

    private static async Task<byte[]?> Read(string address, CancellationTokenSource waiting, Action<int, int>? progress)
    {
        using var answer = await Ask(address, waiting.Token);
        int status = (int)answer.StatusCode;
        if (status == (int)HttpStatusCode.NotFound) return null;
        if (status is (int)HttpStatusCode.Forbidden or (int)HttpStatusCode.TooManyRequests) throw new UnauthorizedAccessException("GitHub refused the request. Try again in an hour.");
        if (!answer.IsSuccessStatusCode) throw new InvalidDataException($"GitHub answered with error {status}.");
        int length = (int)(answer.Content.Headers.ContentLength ?? 0);
        using var body = await Body(answer, waiting.Token);
        using var read = new MemoryStream(length);
        var buffer = new byte[1 << 16];
        for (int count; (count = await body.ReadAsync(buffer, waiting.Token)) > 0;)
        {
            read.Write(buffer, 0, count);
            progress?.Invoke((int)read.Length, length);
            waiting.CancelAfter(Patience);
        }
        return read.ToArray();
    }
}
