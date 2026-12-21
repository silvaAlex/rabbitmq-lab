using Shared.Contracts.Orders;
using System.Text.Json;

namespace Shared.Contracts;

public static class OutboxEventTypes
{
    public const string OrderPlaced = "OrderPlaced";
    public const string PaymentApproved = "PaymentApproved";
    public const string PaymentFailed = "PaymentFailed";
    public const string InventoryReserved = "InventoryReserved";
    public const string InventoryRejected = "InventoryRejected";

    private static readonly IReadOnlyDictionary<string, Type> TypesByName =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            [OrderPlaced] = typeof(OrderPlacedEvent),
            [PaymentApproved] = typeof(PaymentApproved),
            [PaymentFailed] = typeof(PaymentFailed),
            [InventoryReserved] = typeof(InventoryReserved),
            [InventoryRejected] = typeof(InventoryRejected)
        };

    private static readonly IReadOnlyDictionary<Type, string> NamesByType =
        TypesByName.ToDictionary(pair => pair.Value, pair => pair.Key);

    public static string GetName(IOrderEvent message)
    {
        return NamesByType.TryGetValue(message.GetType(), out var name)
            ? name
            : throw new InvalidOperationException($"Event type '{message.GetType().FullName}' is not registered in the outbox.");
    }

    public static Type Resolve(string name)
    {
        return TypesByName.TryGetValue(name, out var type)
            ? type
            : throw new InvalidOperationException($"Unknown outbox event type '{name}'.");
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IOrderEvent Deserialize(string name, string payload)
    {
        var type = Resolve(name);
        var message = JsonSerializer.Deserialize(payload, type, JsonOptions)
            ?? throw new InvalidOperationException($"Could not deserialize outbox event '{name}'.");
        return (IOrderEvent)message;
    }
}
