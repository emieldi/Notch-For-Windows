using Windows.Devices.Geolocation;
using Notch.Core;

namespace Notch.Infrastructure.Windows;

public sealed class WindowsLocationProvider(SettingsStore settings) : ILocationProvider
{
    public async Task<LocationResult> LocateAsync(bool requestPermission, CancellationToken ct = default)
    {
        try
        {
            if (requestPermission)
            {
                // Called only by the foreground expanded UI, never by hover/background polling.
                var access = await Geolocator.RequestAccessAsync().AsTask(ct);
                settings.Value.LocationPermissionRequested = true;
                settings.Value.LocationPermissionGranted = access == GeolocationAccessStatus.Allowed;
                await settings.SaveAsync();
                if (access != GeolocationAccessStatus.Allowed)
                    return new(LocationState.Denied, null, "Location access is off. Enable Windows location or choose a city.");
            }
            if (!settings.Value.LocationPermissionGranted)
                return new(settings.Value.LocationPermissionRequested ? LocationState.Denied : LocationState.PermissionRequired,
                    null, "Enable local weather or choose a city.");
            var locator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
            var position = await locator.GetGeopositionAsync(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(10)).AsTask(ct);
            var point = position.Coordinate.Point.Position;
            return new(LocationState.Available,
                new Place("Current location", "", "", Math.Round(point.Latitude, 2), Math.Round(point.Longitude, 2), "auto"), "Automatic location");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (UnauthorizedAccessException)
        {
            settings.Value.LocationPermissionGranted = false;
            return new(LocationState.Denied, null, "Location access is off. Enable Windows location or choose a city.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        { return new(LocationState.Unavailable, null, "Windows could not find your location. Retry or choose a city."); }
    }
}
