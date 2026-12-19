using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;
using PetSpa.Api.Data;
using PetSpa.Api.Extensions;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.Interfaces.Notification;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Notification;

public sealed class NotificationRegistrationTests
{
    [Theory]
    [InlineData("Testing", null)]
    [InlineData("Production", "false")]
    public async Task Module_ResolvesScopedServices_AndDisabledWorkerNeedsNoDatabase(string environment, string? enabled)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["EmailOutbox:WorkerEnabled"] = enabled, ["EmailOutbox:RetentionEnabled"] = enabled }).Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config)
            .AddSingleton<IHostEnvironment>(new EnvironmentStub { EnvironmentName = environment })
            .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql("Host=127.0.0.1;Port=1;Database=unused"))
            .AddNotificationOutbox();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var first = provider.CreateScope(); using var second = provider.CreateScope();
        var outbox = first.ServiceProvider.GetRequiredService<IEmailOutbox>();
        Assert.Same(outbox, first.ServiceProvider.GetRequiredService<IEmailOutbox>());
        Assert.NotSame(outbox, second.ServiceProvider.GetRequiredService<IEmailOutbox>());
        Assert.IsType<EmailTemplateRenderer>(first.ServiceProvider.GetRequiredService<EmailTemplateRenderer>());
        Assert.NotNull(first.ServiceProvider.GetRequiredService<IOutboxEmailSender>());
        var hostedServices = provider.GetServices<IHostedService>().ToArray();
        Assert.Equal(3, hostedServices.Length);
        Assert.Contains(hostedServices, service => service is ReminderScheduler);
        var worker = Assert.Single(hostedServices.OfType<EmailOutboxWorker>());
        await worker.StartAsync(default);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(default);
        var retention = Assert.Single(hostedServices.OfType<EmailOutboxRetentionService>());
        await retention.StartAsync(default);
        await retention.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await retention.StopAsync(default);
        Assert.NotNull(first.ServiceProvider.GetRequiredService<EmailOutboxAdminService>());
    }

    [Fact]
    public async Task TestingWorker_CanBeExplicitlyEnabled_AndStopsOnCancellation()
    {
        var now = new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var fixture = await FoundationTestSupport.CreateAsync(now);
        await EmailOutboxWorkerTests.AddRow(fixture);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var config = new ConfigurationBuilder().AddConfiguration(EmailTemplateRendererTests.Config)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["EmailOutbox:WorkerEnabled"] = "true" }).Build();
        using var provider = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config)
            .AddSingleton<IHostEnvironment>(new EnvironmentStub { EnvironmentName = "Testing" })
            .AddSingleton<TimeProvider>(fixture.Clock)
            .AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(fixture.Database.ConnectionString))
            .AddNotificationOutbox()
            .AddSingleton<IOutboxEmailSender>(new EmailOutboxWorkerTests.Sender(async (_, _, ct) =>
            { entered.SetResult(); await Task.Delay(Timeout.Infinite, ct); }))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var hostedServices = provider.GetServices<IHostedService>().ToArray();
        Assert.Equal(3, hostedServices.Length);
        Assert.Contains(hostedServices, service => service is ReminderScheduler);
        var worker = Assert.Single(hostedServices.OfType<EmailOutboxWorker>());
        await worker.StartAsync(default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(worker.ExecuteTask!.IsCompleted);
        // Retention stays off in Testing unless explicitly enabled, so it never touches the database here.
        var retention = Assert.Single(hostedServices.OfType<EmailOutboxRetentionService>());
        await retention.StartAsync(default);
        await retention.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await retention.StopAsync(default);
    }

    private sealed class EnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "PetSpa.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
