using System.Data.Common;
using System.Text.Json;
using CheckIn.Application;
using CheckIn.Domain;

namespace CheckIn.Infrastructure.SqlServer;

/// <summary>ADO.NET thuần. Bảng nằm trong database/schema.sql.</summary>
public sealed class SqlStore(Func<DbConnection> connect)
    : IOrderRepository, IUserRepository, ICompanyRepository, IRoleRepository, IPermissionRepository,
      IOrderStatusRepository, IOrderTypeRepository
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

    private const string UserColumns = "SELECT Id,Name,Phone,PasswordHash,RoleId,Status,CompanyId FROM Users ";

    private Task<List<User>> QueryUsers(string where, params (string, object)[] args) =>
        Query(UserColumns + where, r => new User(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
            r.GetGuid(4), Enum.Parse<AccountStatus>(r.GetString(5)), r.GetGuid(6)), args);

    async Task<User?> IUserRepository.GetAsync(Guid id) =>
        (await QueryUsers("WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<User?> IUserRepository.FindByPhoneAsync(string phone) =>
        (await QueryUsers("WHERE Phone=@phone", ("@phone", phone))).FirstOrDefault();

    async Task<IReadOnlyList<User>> IUserRepository.ListAsync() => await QueryUsers("ORDER BY Name");

    async Task IUserRepository.SaveAsync(User u) =>
        await Execute(
            "UPDATE Users SET Name=@name,Phone=@phone,PasswordHash=@hash,RoleId=@role,Status=@status,CompanyId=@company WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO Users(Id,Name,Phone,PasswordHash,RoleId,Status,CompanyId) " +
            "VALUES(@id,@name,@phone,@hash,@role,@status,@company);",
            ("@id", u.Id), ("@name", u.Name), ("@phone", u.Phone), ("@hash", u.PasswordHash),
            ("@role", u.RoleId), ("@status", u.Status.ToString()), ("@company", u.CompanyId));

    private const string CompanyColumns = "SELECT Id,Code,Name,Mst,Address FROM Companies ";

    private Task<List<Company>> QueryCompanies(string where, params (string, object)[] args) =>
        Query(CompanyColumns + where, r => new Company(r.GetGuid(0), r.GetString(1), r.GetString(2),
            r.IsDBNull(3) ? "" : r.GetString(3), r.IsDBNull(4) ? "" : r.GetString(4)), args);

    async Task<Company?> ICompanyRepository.GetAsync(Guid id) =>
        (await QueryCompanies("WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<Company?> ICompanyRepository.FindByCodeAsync(string code) =>
        (await QueryCompanies("WHERE UPPER(Code)=UPPER(@code)", ("@code", code))).FirstOrDefault();

    async Task<IReadOnlyList<Company>> ICompanyRepository.ListAsync() => await QueryCompanies("ORDER BY Name");

    async Task ICompanyRepository.SaveAsync(Company c) =>
        await Execute(
            "UPDATE Companies SET Code=@code,Name=@name,Mst=@mst,Address=@address WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO Companies(Id,Code,Name,Mst,Address) " +
            "VALUES(@id,@code,@name,@mst,@address);",
            ("@id", c.Id), ("@code", c.Code), ("@name", c.Name), ("@mst", c.Mst), ("@address", c.Address));

    async Task ICompanyRepository.DeleteAsync(Guid id) =>
        await Execute("DELETE FROM Companies WHERE Id=@id", ("@id", id));

    private const string RoleColumns = "SELECT Id,Code,Name,Description FROM Roles ";

    private Task<List<Role>> QueryRoles(string where, params (string, object)[] args) =>
        Query(RoleColumns + where, r => new Role(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3)), args);

    async Task<Role?> IRoleRepository.GetAsync(Guid id) =>
        (await QueryRoles("WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<Role?> IRoleRepository.FindByCodeAsync(string code) =>
        (await QueryRoles("WHERE UPPER(Code)=UPPER(@code)", ("@code", code))).FirstOrDefault();

    async Task<IReadOnlyList<Role>> IRoleRepository.ListAsync() => await QueryRoles("ORDER BY Name");

    async Task<IReadOnlyList<Permission>> IRoleRepository.ListPermissionsAsync(Guid roleId) =>
        await Query("SELECT p.Id,p.Code,p.Name FROM Permissions p " +
                    "JOIN RolePermissions rp ON rp.PermissionId=p.Id WHERE rp.RoleId=@role ORDER BY p.Name",
            r => new Permission(r.GetGuid(0), r.GetString(1), r.GetString(2)), [("@role", roleId)]);

    async Task IRoleRepository.SaveAsync(Role role) =>
        await Execute(
            "UPDATE Roles SET Code=@code,Name=@name,Description=@desc WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO Roles(Id,Code,Name,Description) VALUES(@id,@code,@name,@desc);",
            ("@id", role.Id), ("@code", role.Code), ("@name", role.Name), ("@desc", role.Description));

    async Task IRoleRepository.SetPermissionsAsync(Guid roleId, IReadOnlyList<Guid> permissionIds)
    {
        await Execute("DELETE FROM RolePermissions WHERE RoleId=@role", ("@role", roleId));
        foreach (var id in permissionIds)
            await Execute("INSERT INTO RolePermissions(RoleId,PermissionId) VALUES(@role,@perm)",
                ("@role", roleId), ("@perm", id));
    }

    async Task IRoleRepository.DeleteAsync(Guid id) =>
        await Execute("DELETE FROM RolePermissions WHERE RoleId=@id; DELETE FROM Roles WHERE Id=@id", ("@id", id));

    private const string PermissionColumns = "SELECT Id,Code,Name FROM Permissions ";

    private Task<List<Permission>> QueryPermissions(string where, params (string, object)[] args) =>
        Query(PermissionColumns + where, r => new Permission(r.GetGuid(0), r.GetString(1), r.GetString(2)), args);

    async Task<Permission?> IPermissionRepository.GetAsync(Guid id) =>
        (await QueryPermissions("WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<Permission?> IPermissionRepository.FindByCodeAsync(string code) =>
        (await QueryPermissions("WHERE UPPER(Code)=UPPER(@code)", ("@code", code))).FirstOrDefault();

    async Task<IReadOnlyList<Permission>> IPermissionRepository.ListAsync() => await QueryPermissions("ORDER BY Name");

    async Task IPermissionRepository.SaveAsync(Permission permission) =>
        await Execute(
            "UPDATE Permissions SET Code=@code,Name=@name WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO Permissions(Id,Code,Name) VALUES(@id,@code,@name);",
            ("@id", permission.Id), ("@code", permission.Code), ("@name", permission.Name));

    private const string OrderStatusColumns = "SELECT Id,Code,Name,Description,SortOrder FROM OrderStatuses ";

    private Task<List<OrderStatusInfo>> QueryOrderStatuses(string where, params (string, object)[] args) =>
        Query(OrderStatusColumns + where, r => new OrderStatusInfo(r.GetGuid(0), r.GetString(1), r.GetString(2),
            r.IsDBNull(3) ? "" : r.GetString(3), r.GetInt32(4)), args);

    async Task<IReadOnlyList<OrderStatusInfo>> IOrderStatusRepository.ListAsync() =>
        await QueryOrderStatuses("ORDER BY SortOrder");

    async Task<OrderStatusInfo?> IOrderStatusRepository.GetByCodeAsync(string code) =>
        (await QueryOrderStatuses("WHERE UPPER(Code)=UPPER(@code)", ("@code", code))).FirstOrDefault();

    async Task IOrderStatusRepository.SaveAsync(OrderStatusInfo status) =>
        await Execute(
            "UPDATE OrderStatuses SET Code=@code,Name=@name,Description=@desc,SortOrder=@sort WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO OrderStatuses(Id,Code,Name,Description,SortOrder) " +
            "VALUES(@id,@code,@name,@desc,@sort);",
            ("@id", status.Id), ("@code", status.Code), ("@name", status.Name),
            ("@desc", status.Description), ("@sort", status.SortOrder));

    private const string OrderTypeColumns = "SELECT Id,Code,Name,Description,SortOrder FROM OrderTypes ";

    private Task<List<OrderTypeInfo>> QueryOrderTypes(string where, params (string, object)[] args) =>
        Query(OrderTypeColumns + where, r => new OrderTypeInfo(r.GetGuid(0), r.GetString(1), r.GetString(2),
            r.IsDBNull(3) ? "" : r.GetString(3), r.GetInt32(4)), args);

    async Task<IReadOnlyList<OrderTypeInfo>> IOrderTypeRepository.ListAsync() =>
        await QueryOrderTypes("ORDER BY SortOrder");

    async Task<OrderTypeInfo?> IOrderTypeRepository.GetAsync(Guid id) =>
        (await QueryOrderTypes("WHERE Id=@id", ("@id", id))).FirstOrDefault();

    async Task<OrderTypeInfo?> IOrderTypeRepository.GetByCodeAsync(string code) =>
        (await QueryOrderTypes("WHERE UPPER(Code)=UPPER(@code)", ("@code", code))).FirstOrDefault();

    async Task IOrderTypeRepository.SaveAsync(OrderTypeInfo type) =>
        await Execute(
            "UPDATE OrderTypes SET Code=@code,Name=@name,Description=@desc,SortOrder=@sort WHERE Id=@id; " +
            "IF @@ROWCOUNT=0 INSERT INTO OrderTypes(Id,Code,Name,Description,SortOrder) " +
            "VALUES(@id,@code,@name,@desc,@sort);",
            ("@id", type.Id), ("@code", type.Code), ("@name", type.Name),
            ("@desc", type.Description), ("@sort", type.SortOrder));

    async Task IOrderTypeRepository.DeleteAsync(Guid id) =>
        await Execute("DELETE FROM OrderTypes WHERE Id=@id", ("@id", id));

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
