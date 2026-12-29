namespace CheckIn.Domain;

public enum Role { Admin, Driver }

public sealed record User(Guid Id, string Name, string Phone, string PasswordHash, Role Role, bool Active);
