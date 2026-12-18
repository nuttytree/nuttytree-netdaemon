using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NuttyTree.NetDaemon.Infrastructure.Database;

namespace NuttyTree.NetDaemon.Controllers;

[ApiController]
[Route("api/[controller]")]
internal sealed class AppointmentRemindersController(NuttyDbContext dbContext) : ControllerBase
{
    private readonly NuttyDbContext dbContext = dbContext;

    [HttpGet]
    public async Task<IActionResult> GetAppointmentsAsync()
    {
        var appointments = await dbContext.Appointments
            .OrderBy(a => a.NextAnnouncement)
            .Select(a => new
            {
                a.Id,
                a.StartDateTime,
                a.Summary,
                a.NextAnnouncement
            })
            .ToListAsync(HttpContext.RequestAborted);
        return Ok(appointments);
    }
}
