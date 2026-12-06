using System.Collections.Concurrent;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;

namespace MyGroceries.Tests.Infrastructure;

/// <summary>
/// A stand-in for the Ollama receipt reader, scripted per photo (each test uploads its own unique photo, from
/// <see cref="ReceiptPhotos"/>): <see cref="Reads"/> it as a parsed receipt, <see cref="Fails"/> on it, or
/// <see cref="Hangs"/> on it until the read is abandoned. A photo with no script fails as unreadable. Each script
/// answers in order, the last one repeating; <see cref="TimesAsked"/> counts the reads.
/// </summary>
public sealed class FakeReceiptReader : IReceiptReader
{
    private readonly ConcurrentDictionary<string, Queue<Func<CancellationToken, Task<ReceiptReading>>>> _scripts = new();
    private readonly ConcurrentDictionary<string, int> _asked = new();

    public void Reads(byte[] photo, ParsedReceipt receipt) =>
        Then(photo, _ => Task.FromResult(ReceiptReading.Read(receipt)));

    public void Fails(byte[] photo, ReceiptReadFailure failure = ReceiptReadFailure.Unreadable) =>
        Then(photo, _ => Task.FromResult(ReceiptReading.Failed(failure, "scripted failure")));

    public void Hangs(byte[] photo) =>
        Then(photo, async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });

    public int TimesAsked(byte[] photo) => _asked.GetValueOrDefault(Key(photo));

    public Task<ReceiptReading> ReadAsync(ReceiptPhoto photo, CancellationToken ct)
    {
        var key = Key(photo.Bytes);
        _asked.AddOrUpdate(key, 1, (_, n) => n + 1);
        if (!_scripts.TryGetValue(key, out var script))
            return Task.FromResult(ReceiptReading.Failed(ReceiptReadFailure.Unreadable, "no script"));
        lock (script)
            return (script.Count > 1 ? script.Dequeue() : script.Peek())(ct);
    }

    private void Then(byte[] photo, Func<CancellationToken, Task<ReceiptReading>> answer)
    {
        var script = _scripts.GetOrAdd(Key(photo), _ => new Queue<Func<CancellationToken, Task<ReceiptReading>>>());
        lock (script) script.Enqueue(answer);
    }

    private static string Key(byte[] photo) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(photo));
}

/// <summary>Photo bytes for upload tests: each call makes a different photo of the given format.</summary>
public static class ReceiptPhotos
{
    public static byte[] Jpeg(int size = 2048) => Make([0xFF, 0xD8, 0xFF, 0xE0], size);

    public static byte[] Png(int size = 2048) => Make([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A], size);

    public static byte[] WebP(int size = 2048) =>
        Make([(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P'], size);

    public static byte[] Gif(int size = 2048) => Make("GIF89a"u8.ToArray(), size);

    private static byte[] Make(byte[] head, int size)
    {
        var bytes = new byte[size];
        head.CopyTo(bytes, 0);
        Guid.NewGuid().ToByteArray().CopyTo(bytes, head.Length);
        return bytes;
    }
}
