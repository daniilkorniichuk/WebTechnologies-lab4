using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Lab4;

public class BinanceTracker : BackgroundService
{
    public static event Action<string, double>? OnPriceUpdated;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var ws = new ClientWebSocket();
        var uri = new Uri("wss://stream.binance.com:9443/stream?streams=btcusdt@ticker/ethusdt@ticker");
        
        await ws.ConnectAsync(uri, stoppingToken);
        Console.WriteLine("Connected to Binance WebSocket!");

        var buffer = new byte[1024 * 8];

        while (!stoppingToken.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), stoppingToken);
            if (result.MessageType == WebSocketMessageType.Text)
            {
                var json = Encoding.UTF8.GetString(buffer, 0, result.Count);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("data", out var data))
                {
                    var symbol = data.GetProperty("s").GetString();
                    var priceStr = data.GetProperty("c").GetString();

                    if (symbol != null && priceStr != null)
                    {
                        var price = double.Parse(priceStr, CultureInfo.InvariantCulture);
                        OnPriceUpdated?.Invoke(symbol, price);
                        Console.WriteLine($"[Binance] {symbol}: {price}");
                    }
                }
            }
        }
    }
}