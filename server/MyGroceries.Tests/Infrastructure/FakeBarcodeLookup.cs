using System.Collections.Concurrent;
using MyGroceries.Features.BarcodeLookup.Services;

namespace MyGroceries.Tests.Infrastructure;

/// <summary>A stand-in for Open Food Facts: knows only the barcodes it was taught, and records what it was asked.</summary>
public sealed class FakeBarcodeLookup : IBarcodeLookup
{
    private readonly ConcurrentDictionary<string, BarcodeProduct> _known = new();
    private readonly ConcurrentQueue<string> _asked = new();

    public void Know(string barcode, string? name, string? brand, string? quantity) =>
        _known[barcode] = new BarcodeProduct(name, brand, quantity);

    /// <summary>Every barcode the app asked about, in order.</summary>
    public IReadOnlyList<string> Asked => _asked.ToArray();

    public Task<BarcodeProduct?> FindAsync(string barcode, CancellationToken ct)
    {
        _asked.Enqueue(barcode);
        return Task.FromResult(_known.GetValueOrDefault(barcode));
    }
}
