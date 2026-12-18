using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NuttyTree.NetDaemon.Application.AppointmentReminders;
using NuttyTree.NetDaemon.Infrastructure.Database;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

namespace NuttyTree.NetDaemon.Controllers;

// MVC only discovers public controllers, an internal controller is silently ignored and its routes return 404
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MVC requires controllers to be public")]
[ApiController]
[Route("api/[controller]")]
public sealed class AppointmentRemindersController(NuttyDbContext dbContext, IConfiguration configuration) : ControllerBase
{
    private readonly NuttyDbContext dbContext = dbContext;

    private readonly IConfiguration configuration = configuration;

    [HttpGet]
    public async Task<IActionResult> GetAppointmentsAsync()
    {
        var appointmentEntities = await dbContext.Appointments
            .OrderBy(a => a.StartDateTime)
            .ToListAsync(HttpContext.RequestAborted);

        // What will be announced, and for the appointments that are not announced which announcement they are part of
        var groups = AppointmentGrouping.GetReminderGroups(
            appointmentEntities,
            configuration.GetSection("AppointmentReminders:HomeLocation").Get<LocationCoordinates>());

        // The description is left out because it can be long and can contain private details
        var appointments = appointmentEntities
            .Select(a =>
            {
                groups.TryGetValue(a.Id, out var announcement);
                var partOf = announcement == null ? groups.Values.FirstOrDefault(g => g.Appointments.Contains(a)) : null;
                return new
                {
                    a.Id,
                    a.Calendar,
                    a.Summary,
                    a.People,
                    a.Location,
                    a.Latitude,
                    a.Longitude,
                    a.LocationLookupAttempts,
                    a.LastLocationLookup,
                    a.StartDateTime,
                    a.EndDateTime,
                    a.ArriveLeadMinutes,
                    a.AnnouncementTypes,
                    a.Priority,
                    a.TravelMiles,
                    a.TravelMinutes,
                    a.NextTravelTimeUpdate,
                    a.NextAnnouncementType,
                    a.NextAnnouncement,
                    a.LastAnnouncement,
                    Announced = announcement != null,
                    AnnouncedPeople = announcement?.IsGeneric == true ? null : announcement?.People,
                    AnnouncedAppointments = announcement?.Appointments.Select(x => x.Summary),
                    announcement?.IsGeneric,
                    PartOfAnnouncementFor = partOf?.Anchor.Summary,
                };
            })
            .ToList();
        return Ok(appointments);
    }
}
