using System;
using System.Linq;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;
using Bogus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;
using NuttyTree.NetDaemon.Application.Announcements;
using NuttyTree.NetDaemon.Application.Announcements.Models;
using NuttyTree.NetDaemon.Application.AppointmentReminders;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;
using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests.Announcements;

public class AnnouncementsService_Tests
{
    private readonly Faker faker = new();

    private string testMessage;

    private string testPerson;

    private Mock<IHaContext> haContext;

    private Entities entities;

    private AnnouncementsService announcementsService;

    [Fact]
    public async Task SendAnnouncement_AnnouncementIsSent()
    {
        // Arrange
        Arrange();

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent();
    }

    [Fact]
    public async Task SendAnnouncement_NotDayMode_AnnouncementIsNotSent()
    {
        // Arrange
        Arrange(houseModeIsDay: false);

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent(Times.Never);
    }

    [Fact]
    public async Task SendAnnouncement_MelissaIsInBed_AnnouncementIsNotSent()
    {
        // Arrange
        Arrange(melissaIsNotInBed: false);

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent(Times.Never);
    }

    [Fact]
    public async Task SendAnnouncement_WithPersonThatIsHome_AnnouncementIsSent()
    {
        // Arrange
        Arrange();

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, person: testPerson, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent();
    }

    [Fact]
    public async Task SendAnnouncement_WithPersonThatIsNotHome_AnnouncementIsNotSent()
    {
        // Arrange
        Arrange(testPersonIsHome: false);

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, person: testPerson, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent(Times.Never);
    }

    [Fact]
    public async Task SendAnnouncement_WithSeveralPeopleAndOneIsHome_AnnouncementIsSent()
    {
        // Arrange
        Arrange(testPersonIsHome: false);
        var otherPerson = faker.Random.AlphaNumeric(20);
        haContext.Setup(x => x.GetState($"person.{otherPerson.ToLowerInvariant()}"))
            .Returns(new EntityState { State = "home" });

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, person: $"{testPerson},{otherPerson}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent();
    }

    [Fact]
    public async Task SendAnnouncement_WithSeveralPeopleAndNoneAreHome_AnnouncementIsNotSent()
    {
        // Arrange
        Arrange(testPersonIsHome: false);
        var otherPerson = faker.Random.AlphaNumeric(20);
        haContext.Setup(x => x.GetState($"person.{otherPerson.ToLowerInvariant()}"))
            .Returns(new EntityState { State = "not_home" });

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, person: $"{testPerson},{otherPerson}", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent(Times.Never);
    }

    [Theory]
    [InlineData("home", "home", "Melissa and Chris need to leave for Dinner in approximately 30 minutes")]
    [InlineData("work", "home", "Melissa needs to leave for Dinner in approximately 30 minutes")]
    [InlineData("home", "not_home", "Chris needs to leave for Dinner in approximately 30 minutes")]
    public async Task ReminderForSeveralPeople_IsSpokenAndOnlyNamesThePeopleThatAreHome(string chrisState, string melissaState, string expectedMessage)
    {
        // Arrange
        Arrange();
        var group = CreateReminderGroup(chrisState, melissaState);

        // Act
        var (message, people) = group.GetAnnouncement(new AppointmentRemindersOptions { HomeLocation = new LocationCoordinates { Latitude = 44.0, Longitude = -93.0 } }, haContext.Object);
        await announcementsService.SendAnnouncementAsync(message, AnnouncementType.Reminder, person: people, cancellationToken: TestContext.Current.CancellationToken);

        // Assert, the reminder starts with something that is picked at random
        haContext.Verify(
            x => x.CallService(
                "notify",
                "send_message",
                It.IsAny<ServiceTarget>(),
                It.Is<NotifySendMessageParameters>(p => p.Message!.EndsWith(expectedMessage, StringComparison.Ordinal))),
            Times.Once);
    }

    [Fact]
    public async Task ReminderForSeveralPeople_EveryoneThatIsHomeIsGoing_IsSpokenToYou()
    {
        // Arrange, Mayson is not home and is not going
        Arrange();
        var group = CreateReminderGroup("home", "home", "work");

        // Act
        var (message, people) = group.GetAnnouncement(new AppointmentRemindersOptions { HomeLocation = new LocationCoordinates { Latitude = 44.0, Longitude = -93.0 } }, haContext.Object);
        await announcementsService.SendAnnouncementAsync(message, AnnouncementType.Reminder, person: people, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        haContext.Verify(
            x => x.CallService(
                "notify",
                "send_message",
                It.IsAny<ServiceTarget>(),
                It.Is<NotifySendMessageParameters>(p => p.Message!.EndsWith("you need to leave for Dinner in approximately 30 minutes", StringComparison.Ordinal))),
            Times.Once);
    }

    [Fact]
    public async Task ReminderForSeveralPeople_NobodyIsHome_NothingIsSpoken()
    {
        // Arrange
        Arrange();
        var group = CreateReminderGroup("work", "not_home");

        // Act
        var (message, people) = group.GetAnnouncement(new AppointmentRemindersOptions { HomeLocation = new LocationCoordinates { Latitude = 44.0, Longitude = -93.0 } }, haContext.Object);
        await announcementsService.SendAnnouncementAsync(message, AnnouncementType.Reminder, person: people, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        haContext.Verify(
            x => x.CallService("notify", "send_message", It.IsAny<ServiceTarget>(), It.IsAny<NotifySendMessageParameters>()),
            Times.Never);
    }

    [Fact]
    public async Task SendAnnouncement_AnnouncementsAreDisabled_AnnouncementIsNotSent()
    {
        // Arrange
        Arrange(announcementsAreEnabled: false);

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent(Times.Never);
    }

    [Fact]
    public async Task SendCriticalAnnouncement_AnnouncementsAreDisabled_AnnouncementIsSent()
    {
        // Arrange
        Arrange(announcementsAreEnabled: false);

        // Act
        await announcementsService.SendAnnouncementAsync(testMessage, AnnouncementType.General, AnnouncementPriority.Critical, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        VerifyAnnouncementSent();
    }

    [Fact]
    public async Task SendWarningAnnouncement_AnnouncementsAreDisabled_AnnouncementIsNotSent()
    {
        // Arrange
        Arrange(announcementsAreEnabled: false);

        // Act
#pragma warning disable CA1849 // Call async methods when in an async method
        announcementsService.SendAnnouncement(testMessage, AnnouncementType.General, AnnouncementPriority.Warning);
#pragma warning restore CA1849 // Call async methods when in an async method

        // Assert
        await Task.Delay(500, TestContext.Current.CancellationToken);
        VerifyAnnouncementSent(Times.Never);
    }

    [Fact]
    public async Task SendWarningAnnouncement_AnnouncementsAreDisabled_AnnouncementIsNotSentUntilAnnouncementsAreEnabled()
    {
        // Arrange
        Arrange(announcementsAreEnabled: false);

        // Act
#pragma warning disable CA1849 // Call async methods when in an async method
        announcementsService.SendAnnouncement(testMessage, AnnouncementType.General, AnnouncementPriority.Warning);
#pragma warning restore CA1849 // Call async methods when in an async method

        // Assert
        await Task.Delay(500, TestContext.Current.CancellationToken);
        VerifyAnnouncementSent(Times.Never);
        announcementsService.EnableAnnouncements();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        VerifyAnnouncementSent();
    }

    private void Arrange(
        bool houseModeIsDay = true,
        bool melissaIsNotInBed = true,
        bool testPersonIsHome = true,
        bool announcementsAreEnabled = true)
    {
        testMessage = faker.Random.AlphaNumeric(20);
        testPerson = faker.Random.AlphaNumeric(20);

        var stateAllChangeSubject = new Subject<StateChange>();

        var eventsSubject = new Subject<Event>();

        haContext = new Mock<IHaContext>();
        haContext.Setup(x => x.StateAllChanges())
            .Returns(stateAllChangeSubject);
        haContext.Setup(x => x.Events)
            .Returns(eventsSubject);

        entities = new Entities(haContext.Object);
        haContext.Setup(x => x.GetState(entities.Sensor.HouseMode.EntityId))
            .Returns(new EntityState { State = houseModeIsDay ? "Day" : faker.Random.AlphaNumeric(5) });
        haContext.Setup(x => x.GetState(entities.BinarySensor.MelissaIsInBed.EntityId))
            .Returns(new EntityState { State = melissaIsNotInBed ? "off" : "on" });
        haContext.Setup(x => x.GetState($"person.{testPerson.ToLowerInvariant()}"))
            .Returns(new EntityState { State = testPersonIsHome ? "home" : faker.Random.AlphaNumeric(10) });

        var haServices = new Services(haContext.Object);

        var services = new ServiceCollection();
        services.AddSingleton(haContext.Object);
        services.AddSingleton<IEntities>(entities);
        services.AddSingleton<IServices>(haServices);

        var serviceScope = new Mock<IServiceScope>();
        serviceScope.Setup(x => x.ServiceProvider)
            .Returns(services.BuildServiceProvider());

        var serviceScopeFactory = new Mock<IServiceScopeFactory>();
        serviceScopeFactory.Setup(x => x.CreateScope())
            .Returns(serviceScope.Object);

        var hostApplicationLifetime = new Mock<IHostApplicationLifetime>();

        announcementsService = new AnnouncementsService(hostApplicationLifetime.Object, Mock.Of<IRateLimiter<AnnouncementsService>>(), Mock.Of<ILogger<AnnouncementsService>>());
        announcementsService.Initialize(entities, haContext.Object, haServices);

        if (!announcementsAreEnabled)
        {
            announcementsService.DisableAnnouncements(1);
        }
    }

    private ReminderGroup CreateReminderGroup(string chrisState, string melissaState, string maysonState = "home")
    {
        haContext.Setup(x => x.GetState("person.chris")).Returns(new EntityState { State = chrisState });
        haContext.Setup(x => x.GetState("person.melissa")).Returns(new EntityState { State = melissaState });

        // Mayson is home but is not going
        haContext.Setup(x => x.GetState("person.mayson")).Returns(new EntityState { State = maysonState });
        var appointment = new AppointmentEntity("id", "calendar.family", "Dinner", null, "Somewhere", DateTime.UtcNow.AddHours(1))
        {
            People = "Chris,Melissa",
            Latitude = 45.0,
            Longitude = -94.0,
            TravelMinutes = 10,
            NextAnnouncementType = 30,
        };
        return new ReminderGroup(appointment, [appointment], ["Chris", "Melissa"], false, false);
    }

    private void VerifyAnnouncementSent(Func<Times> times = null)
        => haContext.Verify(
            x => x.CallService(
                "notify",
                "send_message",
                It.Is<ServiceTarget>(t => t.EntityIds.Count == 1 && t.EntityIds.Contains(entities.Notify.DevicesEverywhereAnnounce.EntityId)),
                It.Is<NotifySendMessageParameters>(p => p.Message == testMessage)),
            times ?? Times.Once);
}
