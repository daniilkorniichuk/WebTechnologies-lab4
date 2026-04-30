using System.Net.WebSockets;
using Google.Protobuf;
using Lab4.Protos;

public static class WebSocketHandler
{
    private static readonly List<(WebSocket Socket, string Symbol)> _subscribers = new();

    public static async Task Handle(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
        
        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
        var buffer = new byte[1024 * 4];
        
        var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
        var selectedSymbol = System.Text.Encoding.UTF8.GetString(buffer, 0, result.Count).ToUpper();

        var sub = (webSocket, selectedSymbol);
        lock (_subscribers) _subscribers.Add(sub);

        try
        {
            while (webSocket.State == WebSocketState.Open) 
            {
                await Task.Delay(1000);
            }
        }
        finally
        {
            lock (_subscribers) _subscribers.Remove(sub);
        }
    }
    
    public static async Task Broadcast(string symbol, double price)
    {
        byte[]? messageBytes = null;
        List<WebSocket> targets;

        lock (_subscribers)
        {
            targets = _subscribers
                .Where(s => s.Symbol == symbol || s.Symbol == "ALL")
                .Select(s => s.Socket)
                .ToList();
        }

        if (targets.Count > 0)
        {
            var update = new ResourceUpdate { Symbol = symbol, Price = price, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            messageBytes = update.ToByteArray();

            foreach (var socket in targets)
            {
                if (socket.State == WebSocketState.Open)
                    await socket.SendAsync(new ArraySegment<byte>(messageBytes), WebSocketMessageType.Binary, true, CancellationToken.None);
            }
        }
    }
}