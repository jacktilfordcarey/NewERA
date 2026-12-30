namespace NewERA.POS.Server;

/// <summary>The HTTP API the tills use.</summary>
public static class PosServer
{
    public const string ServiceName = "NewERAPOSServer";

    public static WebApplication Build(PosStore store, string url, string[]? args = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args ?? [],
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Host.UseWindowsService(options => options.ServiceName = ServiceName);
        builder.WebHost.UseUrls(url);
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        var app = builder.Build();

        app.Use(async (context, next) =>
        {
            try
            {
                await next();
            }
            catch (PosException ex)
            {
                context.Response.StatusCode = ex.Status;
                await context.Response.WriteAsJsonAsync(ex.Error);
            }
            catch (ArgumentException ex)
            {
                // A value that cannot be stored exactly.
                context.Response.StatusCode = 400;
                await context.Response.WriteAsJsonAsync(new ErrorResponse(ErrorCodes.Invalid, ex.Message));
            }
        });

        var api = app.MapGroup("/api");
        api.MapGet("/sync", (string? menu, string? orders) => store.Sync(menu ?? "", orders ?? ""));
        api.MapGet("/day", () => store.Day());
        api.MapPost("/orders", (PlaceOrderRequest request) => store.Place(request));
        api.MapPut("/tables/{table:int}/order", (int table, ChangeTableRequest request) => store.ChangeTable(table, request));
        api.MapPost("/tables/{table:int}/pay", (int table, PayTableRequest request) => store.PayTable(table, request));
        api.MapPost("/requests/{id}/abandon", (string id) => new AbandonResponse(store.Abandon(id)));
        api.MapPost("/menu/items", (AddItemRequest request) => store.AddItem(request));
        api.MapPut("/menu/items/{id:int}", (int id, MenuItem item) =>
        {
            item.Id = id;
            return store.UpdateItem(item);
        });
        api.MapDelete("/menu/items/{id:int}", (int id, int version) => store.DeleteItem(id, version));
        return app;
    }
}
