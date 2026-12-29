using System.Data.Common;
using System.Text.Json;
using CheckIn.Application;
using CheckIn.Domain;

namespace CheckIn.Infrastructure.SqlServer;

/// <summary>ADO.NET thuần. Bảng nằm trong database/schema.sql.</summary>
public sealed class SqlStore(Func<DbConnection> connect) : IOrderRepository, IUserRepository
{
    async Task<Order?> IOrderRepository.GetAsync(Guid id) =>
        (await QueryOrders("SELECT Data, Version FROM Orders WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<IReadOnlyList<Order>> IOrderRepository.ListAsync(DateTimeOffset from, DateTimeOffset to, Guid? driverId) =>
        await QueryOrders(
            "SELECT Data, Version FROM Orders WHERE PickupAt>=@from AND PickupAt<@to " +
            (driverId is null ? "" : "AND DriverId=@driver ") + "ORDER BY PickupAt",
            driverId is null
                ? [("@from", from), ("@to", to)]
                : [("@from", from), ("@to", to), ("@driver", driverId.Value)]);

    async Task IOrderRepository.AddAsync(Order order) =>
        await Execute("INSERT INTO Orders(Id,Code,PickupAt,DriverId,Status,Version,Data) " +
            "VALUES(@id,@code,@pickup,@driver,@status,0,@data)", Params(order));

    async Task IOrderRepository.UpdateAsync(Order order)
    {
        var rows = await Execute("UPDATE Orders SET Code=@code,PickupAt=@pickup,DriverId=@driver,Status=@status," +
            "Data=@data,Version=Version+1 WHERE Id=@id AND Version=@version",
            [.. Params(order), ("@version", order.Version)]);
        if (rows == 0) throw new ConflictException();
    }

    private static (string, object)[] Params(Order o)
    {
        var s = o.ToState();
        return
        [
            ("@id", s.Id), ("@code", s.Code), ("@pickup", s.Details.PickupAt),
            ("@driver", (object?)s.DriverId ?? DBNull.Value), ("@status", s.Status.ToString()),
            ("@data", JsonSerializer.Serialize(s))
        ];
    }

    private Task<List<Order>> QueryOrders(string sql, params (string, object)[] args) =>
        Query(sql, r => Order.Restore(
            JsonSerializer.Deserialize<OrderState>(r.GetString(0))! with { Version = r.GetInt32(1) }), args);

    private const string UserColumns = "SELECT Id,Name,Phone,PasswordHash,Role,Active FROM Users ";

    private Task<List<User>> QueryUsers(string where, params (string, object)[] args) =>
        Query(UserColumns + where, r => new User(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
            Enum.Parse<Role>(r.GetString(4)), r.GetBoolean(5)), args);

    async Task<User?> IUserRepository.GetAsync(Guid id) =>
        (await QueryUsers("WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<User?> IUserRepository.FindByPhoneAsync(string phone) =>
        (await QueryUsers("WHERE Phone=@phone", ("@phone", phone))).FirstOrDefault();

    async Task<IReadOnlyList<User>> IUserRepository.ListAsync() => await QueryUsers("ORDER BY Name");

    async Task IUserRepository.SaveAsync(User u) =>
        await Execute(
            "UPDATE Users SET Name=@name,Phone=@phone,PasswordHash=@hash,Role=@role,Active=@active WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO Users(Id,Name,Phone,PasswordHash,Role,Active) " +
            "VALUES(@id,@name,@phone,@hash,@role,@active);",
            ("@id", u.Id), ("@name", u.Name), ("@phone", u.Phone), ("@hash", u.PasswordHash),
            ("@role", u.Role.ToString()), ("@active", u.Active));

    private async Task<DbCommand> Command(DbConnection c, string sql, (string Name, object Value)[] args)
    {
        await c.OpenAsync();
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }

    private async Task<int> Execute(string sql, params (string, object)[] args)
    {
        await using var c = connect();
        await using var cmd = await Command(c, sql, args);
        return await cmd.ExecuteNonQueryAsync();
    }

    private async Task<List<T>> Query<T>(string sql, Func<DbDataReader, T> map, (string, object)[] args)
    {
        await using var c = connect();
        await using var cmd = await Command(c, sql, args);
        await using var reader = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await reader.ReadAsync()) list.Add(map(reader));
        return list;
    }
}
