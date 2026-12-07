using System.Text.Json.Serialization;

namespace Parkiny.Shared.Core;

/// <summary>A role held by a user (data-model.md <c>UserRole.Role</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Role>))]
public enum Role
{
    Driver,
    ParkingOwner,
    Administrator,
}

/// <summary>Account status (data-model.md <c>User.Status</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserStatus>))]
public enum UserStatus
{
    Active,
    Suspended,
}

/// <summary>Vehicle type (data-model.md <c>Vehicle.Type</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VehicleType>))]
public enum VehicleType
{
    Car,
    Motorcycle,
    Van,
}
