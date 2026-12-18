using System.ComponentModel.DataAnnotations;

namespace NuttyTree.NetDaemon.Infrastructure.Database.Entities;

public sealed class AppointmentEntity
{
    public AppointmentEntity(
        string id,
        string calendar,
        string summary,
        string? description,
        string? location,
        DateTime startDateTime)
    {
        Id = id;
        Calendar = calendar;
        Summary = summary;
        Description = description;
        Location = location;
        StartDateTime = startDateTime;
    }

    [MaxLength(100)]
    public string Id { get; set; }

    [MaxLength(100)]
    public string Calendar { get; set; }

    [MaxLength(100)]
    public string Summary { get; set; }

    [MaxLength(4000)]
    public string? Description { get; set; }

    [MaxLength(100)]
    public string? Location { get; set; }

    public DateTime StartDateTime { get; set; }

    public DateTime? EndDateTime { get; set; }

    // The names of the people the appointment is for, separated by commas
    [MaxLength(100)]
    public string? People { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public int LocationLookupAttempts { get; set; }

    public DateTime? LastLocationLookup { get; set; }

    public int? ArriveLeadMinutes { get; set; }

    [MaxLength(100)]
    public string? AnnouncementTypes { get; set; }

    public int? NextAnnouncementType { get; set; }

    public DateTime? NextAnnouncement { get; set; }

    public DateTime? LastAnnouncement { get; set; }

    public bool Priority { get; set; }

    public double? TravelMiles { get; set; }

    public double? TravelMinutes { get; set; }

    public DateTime? NextTravelTimeUpdate { get; set; }
}
