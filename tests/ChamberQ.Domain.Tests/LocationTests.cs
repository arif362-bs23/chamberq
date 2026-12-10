using ChamberQ.Application.Doctors;
using ChamberQ.Domain.Scheduling;

namespace ChamberQ.Domain.Tests;

public sealed class LocationTests
{
    [Fact]
    public void Distance_between_two_Dhaka_neighbourhoods_is_realistic()
    {
        // Dhanmondi to Uttara is about 13 km as the crow flies.
        var km = Geo.DistanceKm(23.7542, 90.3735, 23.8740, 90.3985);
        km.ShouldBeInRange(12.5, 14.5);
        Geo.DistanceKm(23.75, 90.37, 23.75, 90.37).ShouldBe(0, 1e-9);
    }

    [Fact]
    public void Chamber_location_needs_both_coordinates_and_valid_ranges()
    {
        var chamber = new Chamber(Guid.NewGuid(), "Test", "Road 1, Dhaka", "Asia/Dhaka");
        chamber.HasLocation.ShouldBeFalse();

        chamber.SetLocation("  Mirpur ", 23.80691234567, 90.3687);
        chamber.Area.ShouldBe("Mirpur");
        chamber.Latitude.ShouldBe(23.806912);
        chamber.HasLocation.ShouldBeTrue();

        Should.Throw<ArgumentException>(() => chamber.SetLocation("x", 23.8, null));
        Should.Throw<ArgumentOutOfRangeException>(() => chamber.SetLocation("x", 123, 90));

        chamber.SetLocation(null, null, null);
        chamber.HasLocation.ShouldBeFalse();
        chamber.Area.ShouldBeNull();
    }

    [Theory]
    [InlineData(23.8, 90.4, true)]
    [InlineData(null, 90.4, false)]
    [InlineData(95.0, 90.4, false)]
    [InlineData(23.8, 190.0, false)]
    public void Patient_position_is_only_used_when_valid(double? lat, double? lng, bool valid) =>
        PatientPosition.From(lat, lng).HasValue.ShouldBe(valid);
}
