using System.Text.Json;
using System.Text.Json.Serialization;
using CheckIn.Domain;

namespace CheckIn.Infrastructure.Json;

/// <summary>
/// Trạng thái đơn lưu dạng chuỗi ("Accepted") để đọc được trong file JSON.
/// File cũ lưu dạng số nên vẫn đọc được.
/// </summary>
internal sealed class OrderStatusConverter : JsonConverter<OrderStatus>
{
    public override OrderStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => Enum.Parse<OrderStatus>(reader.GetString()!, true),
            JsonTokenType.Number => (OrderStatus)reader.GetInt32(),
            _ => throw new JsonException($"Trạng thái đơn không hợp lệ: {reader.TokenType}")
        };

    public override void Write(Utf8JsonWriter writer, OrderStatus value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
