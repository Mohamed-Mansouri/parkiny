namespace Parkiny.Client.Modules.ParkingBuilder.Components;

/// <summary>A point on the map (data-model.md <c>Parking.Latitude</c>, <c>Parking.Longitude</c>).</summary>
public readonly record struct GeoPoint(decimal Latitude, decimal Longitude);
