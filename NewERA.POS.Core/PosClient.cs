using System.Net.Http.Json;
using System.Text.Json;

namespace NewERA.POS;

/// <summary>The server refused the request, and nothing was saved.</summary>
public sealed class PosRejectedException(ErrorResponse error) : Exception(error.Message)
{
    public ErrorResponse Error { get; } = error;
}

/// <summary>No answer from the server, so the till does not know whether the request was carried out.</summary>
public sealed class PosUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A till's connection to the server.</summary>
public sealed class PosClient : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient http;

    // The server is on the local network, so a proxy set up for the internet must not be used.
    public PosClient(string serverUrl, TimeSpan? timeout = null) =>
        http = new HttpClient(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(4) })
        {
            BaseAddress = new Uri(serverUrl),
            Timeout = timeout ?? TimeSpan.FromSeconds(8)
        };

    public void Dispose() => http.Dispose();

    public Task<SyncResponse> Sync(string menuStamp = "", string ordersStamp = "") =>
        Send<SyncResponse>(HttpMethod.Get, $"api/sync?menu={Uri.EscapeDataString(menuStamp)}&orders={Uri.EscapeDataString(ordersStamp)}");

    public Task<SavedOrder> Place(PlaceOrderRequest request) =>
        Send<SavedOrder>(HttpMethod.Post, "api/orders", request);

    public Task<SavedOrder> ChangeTable(int table, ChangeTableRequest request) =>
        Send<SavedOrder>(HttpMethod.Put, $"api/tables/{table}/order", request);

    public Task<List<SavedOrder>> PayTable(int table, PayTableRequest request) =>
        Send<List<SavedOrder>>(HttpMethod.Post, $"api/tables/{table}/pay", request);

    public async Task<SavedOrder?> Abandon(string requestId) =>
        (await Send<AbandonResponse>(HttpMethod.Post, $"api/requests/{Uri.EscapeDataString(requestId)}/abandon").ConfigureAwait(false)).Order;

    public Task<DayResponse> Day() => Send<DayResponse>(HttpMethod.Get, "api/day");

    public Task<MenuItem> AddItem(AddItemRequest request) =>
        Send<MenuItem>(HttpMethod.Post, "api/menu/items", request);

    public Task<MenuItem> UpdateItem(MenuItem item) =>
        Send<MenuItem>(HttpMethod.Put, $"api/menu/items/{item.Id}", item);

    public Task<bool> DeleteItem(int id, int version) =>
        Send<bool>(HttpMethod.Delete, $"api/menu/items/{id}?version={version}");

    private async Task<T> Send<T>(HttpMethod method, string path, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body != null) request.Content = JsonContent.Create(body, body.GetType(), options: Json);
            using var response = await http.SendAsync(request).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<T>(Json).ConfigureAwait(false)
                    ?? throw new PosUnavailableException("The server sent an empty answer.");

            var status = (int)response.StatusCode;
            // Only a 4xx with our error body is a definite "nothing was saved".
            if (status is >= 400 and < 500 &&
                await response.Content.ReadFromJsonAsync<ErrorResponse>(Json).ConfigureAwait(false) is { Code: not null } error)
                throw new PosRejectedException(error);
            throw new PosUnavailableException($"The server answered {status}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or NotSupportedException)
        {
            throw new PosUnavailableException(ex.Message, ex);
        }
    }
}
