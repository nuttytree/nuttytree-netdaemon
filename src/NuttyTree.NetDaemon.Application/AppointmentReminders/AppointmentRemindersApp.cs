using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NuttyTree.NetDaemon.Application.Announcements;
using NuttyTree.NetDaemon.Application.Announcements.Models;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Models;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.ExternalServices.Nominatim;
using NuttyTree.NetDaemon.Infrastructure.Database;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Extensions;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using NuttyTree.NetDaemon.Infrastructure.Scheduler;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders;

[NetDaemonApp]
internal sealed class AppointmentRemindersApp : IDisposable
{
    private readonly AppointmentRemindersOptions options;

    private readonly ITaskScheduler taskScheduler;

    private readonly IServiceScopeFactory serviceScopeFactory;

    private readonly IEntities homeAssistantEntities;

    private readonly IAddressGeocoder addressGeocoder;

    private readonly IGoogleTravelTimes googleTravelTimes;

    private readonly IAnnouncementsService announcementsService;

    private readonly IHaContext haContext;

    private readonly IServices homeAssistantServices;

    private readonly CancellationToken applicationStopping;

    private readonly ILogger<AppointmentRemindersApp> logger;

    private readonly IDisposable appointmentUpdatesTask;

    private readonly ITriggerableTask travelTimeUpdatesTask;

    private readonly ITriggerableTask announcementsTask;

    private TaskCompletionSource<AppointmentRemindersServiceType> serviceTrigger = new();

    public AppointmentRemindersApp(
        IOptions<AppointmentRemindersOptions> options,
        ITaskScheduler taskScheduler,
        IServiceScopeFactory serviceScopeFactory,
        IEntities homeAssistantEntities,
        IAddressGeocoder addressGeocoder,
        IGoogleTravelTimes googleTravelTimes,
        IAnnouncementsService announcementsService,
        IHaContext haContext,
        IServices homeAssistantServices,
        IHostApplicationLifetime applicationLifetime,
        ILogger<AppointmentRemindersApp> logger)
    {
        this.options = options.Value;
        this.taskScheduler = taskScheduler;
        this.serviceScopeFactory = serviceScopeFactory;
        this.homeAssistantEntities = homeAssistantEntities;
        this.addressGeocoder = addressGeocoder;
        this.googleTravelTimes = googleTravelTimes;
        this.announcementsService = announcementsService;
        this.haContext = haContext;
        this.homeAssistantServices = homeAssistantServices;
        applicationStopping = applicationLifetime.ApplicationStopping;
        this.logger = logger;

        appointmentUpdatesTask = taskScheduler.CreatePeriodicTask(TimeSpan.FromSeconds(options.Value.AppointmentUpdatesSchedulePeriod), UpdateAppointmentsFromHomeAssistantAsync);
        travelTimeUpdatesTask = taskScheduler.CreateTriggerableSelfSchedulingTask(UpdateAppointmentReminderTravelTimesAsync, TimeSpan.FromSeconds(30));
        announcementsTask = taskScheduler.CreateTriggerableSelfSchedulingTask(AnnounceAppointmentRemindersAsync, TimeSpan.FromSeconds(30));

        _ = HandleServiceCallAsync();
        haContext.RegisterServiceCallBack<object>(
            "appointment_reminders_cancel_last_reminder",
            _ => serviceTrigger.TrySetResult(AppointmentRemindersServiceType.CancelLastReminder));
    }

    public void Dispose()
    {
        appointmentUpdatesTask.Dispose();
        travelTimeUpdatesTask.Dispose();
        announcementsTask.Dispose();
    }

    private async Task UpdateAppointmentsFromHomeAssistantAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = serviceScopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<NuttyDbContext>();
            foreach (var calendar in new[] { homeAssistantEntities.Calendar.Family, homeAssistantEntities.Calendar.Troop479, homeAssistantEntities.Calendar.ChrisChurch, homeAssistantEntities.Calendar.MaysonChurch })
            {
                var homeAssistantAppointments = (await calendar
                    .GetEventsAsync(DateTime.Now.AddHours(-1), TimeSpan.FromDays(30)))
                    .Where(a => !string.IsNullOrWhiteSpace(a.Location) || IsChurchCalendar(a.Calendar)) // Church events are always at the church
                    .Where(a => !a.IsAllDay) // All day appointments start at midnight so they would be announced in the middle of the night
                    .Where(a => a.Calendar != ScoutsCalendarEntityId)
                    .ToList();
                var appointments = await dbContext.Appointments
                    .Where(a => a.Calendar == calendar.EntityId)
                    .ToListAsync(cancellationToken);

                var oldAppointments = appointments
                    .Where(a => !homeAssistantAppointments.Any(h => h.Id == a.Id));
                if (oldAppointments.Any())
                {
                    dbContext.Appointments.RemoveRange(oldAppointments);
                    await dbContext.SaveChangesAsync(cancellationToken);
                }

                foreach (var homeAssistantAppointment in homeAssistantAppointments)
                {
                    var appointment = appointments.FirstOrDefault(a => a.Id == homeAssistantAppointment.Id);
                    if (appointment == null)
                    {
                        logger.LogInformation(
                            "Found new appointment {AppointmentSummary} at {AppointmentStart} in Home Assistant",
                            homeAssistantAppointment.Summary,
                            homeAssistantAppointment.Start);

                        appointment = homeAssistantAppointment.ToAppointmentEntity();
                        if (IsChurchCalendar(appointment.Calendar))
                        {
                            appointment.Location = RidgewoodChurchName;
                        }

                        appointment.SetChurchAssignmentSummary();
                        appointment.SetAppointmentPeople();
                        var coordinates = appointment.GetKnownLocationCoordinates(options)
                            ?? (await addressGeocoder.GetAddressLocationFromAddressAsync(appointment.Location, options.HomeLocation))?.Location;
                        if (coordinates != null)
                        {
                            appointment.SetLocationCoordinates(coordinates);
                        }
                        else
                        {
                            // The location is looked up again when the travel time is updated
                            logger.LogWarning("Unable to determine the location of appointment {AppointmentSummary} at {AppointmentLocation}", appointment.Summary, appointment.Location);
                        }

                        appointment.SetAppointmentReminderOptions(options, haContext);

                        dbContext.Add(appointment);
                        await dbContext.SaveChangesAsync(cancellationToken);
                        travelTimeUpdatesTask.Trigger();
                    }
                    else if (appointment.HasChanged(homeAssistantAppointment))
                    {
                        logger.LogInformation(
                            "Found updated appointment {AppointmentSummary} at {AppointmentStart} in Home Assistant",
                            homeAssistantAppointment.Summary,
                            homeAssistantAppointment.Start);

                        appointment.Update(homeAssistantAppointment);
                        appointment.SetChurchAssignmentSummary();
                        appointment.SetAppointmentPeople();
                        appointment.SetAppointmentReminderOptions(options, haContext);

                        await dbContext.SaveChangesAsync(cancellationToken);
                        travelTimeUpdatesTask.Trigger();
                    }
                    else
                    {
                        // The end is only used to know how long people are at a place so the reminder does not need to be redone
                        appointment.EndDateTime = homeAssistantAppointment.End;
                        if (dbContext.ChangeTracker.HasChanges())
                        {
                            await dbContext.SaveChangesAsync(cancellationToken);
                        }
                    }
                }
            }

            // Who is home and who is going together decide how early to leave, so it is checked again for all of the appointments
            var allAppointments = await dbContext.Appointments.ToListAsync(cancellationToken);
            var groups = AppointmentGrouping.GetReminderGroups(allAppointments, options.HomeLocation);
            foreach (var appointment in allAppointments)
            {
                groups.TryGetValue(appointment.Id, out var group);
                appointment.UpdateLeadMinutes(options, haContext, group);
            }

            if (dbContext.ChangeTracker.HasChanges())
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception ex)
        {
            HandleException(ex, nameof(UpdateAppointmentsFromHomeAssistantAsync));
        }
    }

    private async Task<TimeSpan> UpdateAppointmentReminderTravelTimesAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = serviceScopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<NuttyDbContext>();
            var nextTwoAppointments = await dbContext.Appointments
                .Where(a => a.NextTravelTimeUpdate != null)
                .OrderBy(a => a.NextTravelTimeUpdate)
                .Take(2)
                .ToListAsync(cancellationToken);

            var appointment = nextTwoAppointments.FirstOrDefault();
            if (appointment == null)
            {
                return TimeSpan.MaxValue;
            }
            else if (appointment.NextTravelTimeUpdate <= DateTime.UtcNow)
            {
                // The people that are home can be different than the last time
                var groups = AppointmentGrouping.GetReminderGroups(await dbContext.Appointments.ToListAsync(cancellationToken), options.HomeLocation);
                groups.TryGetValue(appointment.Id, out var group);
                appointment.UpdateLeadMinutes(options, haContext, group);

                if (appointment.GetLeaveDateTime() > DateTime.UtcNow)
                {
                    logger.LogInformation(
                        "Updating the travel time for appointment {AppointmentSummary} at {AppointmentStart}",
                        appointment.Summary,
                        appointment.StartDateTime);

                    if (!appointment.HasLocationCoordinates() && appointment.CanLookUpLocation())
                    {
                        appointment.LocationLookupAttempts++;
                        appointment.LastLocationLookup = DateTime.UtcNow;
                        var location = (await addressGeocoder.GetAddressLocationFromAddressAsync(appointment.Location, options.HomeLocation))?.Location;
                        if (location != null)
                        {
                            appointment.SetLocationCoordinates(location);
                        }
                        else if (appointment.LocationLookupAttempts >= MaxLocationLookupAttempts)
                        {
                            logger.LogWarning(
                                "Giving up finding the coordinates of {AppointmentLocation} for appointment {AppointmentSummary} after {Attempts} attempts, Google will be given the address instead",
                                appointment.Location,
                                appointment.Summary,
                                appointment.LocationLookupAttempts);
                        }
                    }

                    if (!appointment.HasLocationCoordinates() && string.IsNullOrWhiteSpace(appointment.Location))
                    {
                        appointment.SetLocationNotFound();
                    }
                    else
                    {
                        // If we could not find the coordinates Google is given the address as is
                        var travelTime = !appointment.HasLocationCoordinates()
                            ? await googleTravelTimes.GetTravelTimeAsync(options.HomeLocation, appointment.Location, appointment.GetArriveDateTime(), appointment.TravelMinutes)
                            : appointment.GetLocationCoordinates().Equals(options.HomeLocation)
                                ? new TravelTime(0, 0)
                                : await googleTravelTimes.GetTravelTimeAsync(options.HomeLocation, appointment.GetLocationCoordinates(), appointment.GetArriveDateTime(), appointment.TravelMinutes);

                        // If a Scouts appointment is more than 25 miles away it is pretty sure bet we are meeting at the Church so update the location and re-calculate the travel time
                        if (appointment.Calendar == ScoutsCalendarEntityId && travelTime?.Miles > 25)
                        {
                            appointment.SetLocationCoordinates(DefaultScoutsLocation);
                            travelTime = await googleTravelTimes.GetTravelTimeAsync(options.HomeLocation, DefaultScoutsLocation, appointment.GetArriveDateTime(), appointment.TravelMinutes);
                        }

                        appointment.SetTravelTime(travelTime, options);
                    }
                }
                else
                {
                    appointment.NextTravelTimeUpdate = null;
                }

                await dbContext.SaveChangesAsync(cancellationToken);

                announcementsTask.Trigger();

                return nextTwoAppointments
                    .Where(a => a.NextTravelTimeUpdate != null)
                    .OrderBy(a => a.NextTravelTimeUpdate)
                    .Select(a => a.NextTravelTimeUpdate - DateTime.UtcNow)
                    .FirstOrDefault() ?? TimeSpan.MaxValue;
            }
            else
            {
                return appointment.NextTravelTimeUpdate!.Value - DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            HandleException(ex, nameof(UpdateAppointmentReminderTravelTimesAsync));
            return TimeSpan.FromSeconds(30);
        }
    }

    private async Task<TimeSpan> AnnounceAppointmentRemindersAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = serviceScopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<NuttyDbContext>();
            var nextTwoAppointments = await dbContext.Appointments
                .Where(a => a.NextAnnouncement != null)
                .OrderBy(a => a.NextAnnouncement)
                .Take(2)
                .ToListAsync(cancellationToken);

            var appointmentToAnnounce = nextTwoAppointments.FirstOrDefault();
            if (appointmentToAnnounce == null)
            {
                return TimeSpan.MaxValue;
            }
            else if (appointmentToAnnounce.NextAnnouncement <= DateTime.UtcNow)
            {
                // Appointments at the same place are announced together and people that are already there are not told to leave
                var isPartOfAnotherAnnouncement = false;

                // Only announce if the reminder is no more than 5 minutes late
                if (appointmentToAnnounce.NextAnnouncement > DateTime.UtcNow.AddMinutes(-5))
                {
                    var groups = AppointmentGrouping.GetReminderGroups(await dbContext.Appointments.ToListAsync(cancellationToken), options.HomeLocation);
                    if (groups.TryGetValue(appointmentToAnnounce.Id, out var group))
                    {
                        logger.LogInformation(
                            "Announcing {AnnouncementType} reminder for appointment {AppointmentSummary} at {AppointmentStart}",
                            appointmentToAnnounce.NextAnnouncementType,
                            appointmentToAnnounce.Summary,
                            appointmentToAnnounce.StartDateTime);

                        var (message, people) = group.GetAnnouncement(options, haContext);
                        await announcementsService.SendAnnouncementAsync(
                            message,
                            AnnouncementType.Reminder,
                            group.Priority ? AnnouncementPriority.Critical : AnnouncementPriority.Information,
                            people,
                            cancellationToken);
                    }
                    else
                    {
                        isPartOfAnotherAnnouncement = true;
                        logger.LogInformation(
                            "Not announcing {AnnouncementType} reminder for appointment {AppointmentSummary} at {AppointmentStart} because it is part of another announcement or everyone is already there",
                            appointmentToAnnounce.NextAnnouncementType,
                            appointmentToAnnounce.Summary,
                            appointmentToAnnounce.StartDateTime);
                    }
                }

                appointmentToAnnounce.UpdateNextAnnouncementTypeAndTime(announced: !isPartOfAnotherAnnouncement);
                await dbContext.SaveChangesAsync(cancellationToken);

                return nextTwoAppointments
                    .Where(a => a.NextAnnouncement != null)
                    .OrderBy(a => a.NextAnnouncement)
                    .Select(a => a.NextAnnouncement - DateTime.UtcNow)
                    .FirstOrDefault() ?? TimeSpan.MaxValue;
            }
            else
            {
                return appointmentToAnnounce.NextAnnouncement!.Value - DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            HandleException(ex, nameof(AnnounceAppointmentRemindersAsync));
            return TimeSpan.FromSeconds(30);
        }
    }

    private async Task HandleServiceCallAsync()
    {
        while (!applicationStopping.IsCancellationRequested)
        {
            try
            {
#pragma warning disable VSTHRD003 // Avoid awaiting foreign Tasks
                var serviceType = await serviceTrigger.Task;
#pragma warning restore VSTHRD003 // Avoid awaiting foreign Tasks
                serviceTrigger = new TaskCompletionSource<AppointmentRemindersServiceType>();

                logger.LogInformation("Service {ServiceType} was called", serviceType);

                using var scope = serviceScopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<NuttyDbContext>();
                switch (serviceType)
                {
                    case AppointmentRemindersServiceType.CancelLastReminder:
                        var lastReminder = await dbContext.Appointments
                            .OrderByDescending(a => a.LastAnnouncement)
                            .FirstOrDefaultAsync(applicationStopping);
                        lastReminder?.CancelReminder();
                        break;
                    default:
                        break;
                }

                await dbContext.SaveChangesAsync(applicationStopping);
            }
            catch (Exception ex)
            {
                HandleException(ex, nameof(HandleServiceCallAsync));
            }
        }
    }

    private void HandleException(Exception exception, string taskName)
    {
        logger.LogError(exception, "Exception in appointment reminders task: {TaskName}", taskName);
        if (options.NotificationOfExceptions)
        {
            homeAssistantServices.Notify.MobileAppPhoneChris(new NotifyMobileAppPhoneChrisParameters
            {
                Title = $"Appointment Reminders Exception: {taskName}",
                Message = exception.Message,
            });
        }
    }
}
