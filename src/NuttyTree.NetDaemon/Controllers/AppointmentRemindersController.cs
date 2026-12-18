using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NuttyTree.NetDaemon.Infrastructure.Database;

namespace NuttyTree.NetDaemon.Controllers;

// MVC only discovers public controllers, an internal controller is silently ignored and its routes return 404
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MVC requires controllers to be public")]
[ApiController]
[Route("api/[controller]")]
public sealed class AppointmentRemindersController(NuttyDbContext dbContext) : ControllerBase
{
    private readonly NuttyDbContext dbContext = dbContext;

    [HttpGet]
    public async Task<IActionResult> GetAppointmentsAsync()
    {
        // The description is left out because it can be long and can contain private details
        var appointments = await dbContext.Appointments
            .OrderBy(a => a.StartDateTime)
            .Select(a => new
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
                a.ArriveLeadMinutes,
                a.AnnouncementTypes,
                a.Priority,
                a.TravelMiles,
                a.TravelMinutes,
                a.NextTravelTimeUpdate,
                a.NextAnnouncementType,
                a.NextAnnouncement,
                a.LastAnnouncement,
            })
            .ToListAsync(HttpContext.RequestAborted);
        return Ok(appointments);
    }
}
