using Aspire.Hosting.Azure;
using MessagingToolbox.AppHost;
using MessagingToolbox.Aspire.Hosting;
using Projects;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<AzureServiceBusResource> messaging = builder.AddAzureServiceBus("messaging")
    .RunAsEmulator(emulator => emulator
        .WithImageTag("2.0.1"));

messaging.AddServiceBusQueue("orders");
messaging.AddServiceBusQueue("billing-requests");

IResourceBuilder<AzureServiceBusTopicResource> billing = messaging.AddServiceBusTopic("billing-events");
billing.AddServiceBusSubscription("processor");
billing.AddServiceBusSubscription("processor2");

// A second namespace demonstrates the multi-connection story: each WithMessagingToolboxConnection
// call composes independently and the toolbox shows both connections side by side.
IResourceBuilder<AzureServiceBusResource> audit = builder.AddAzureServiceBus("audit")
    .RunAsEmulator(emulator => emulator
        .WithImageTag("2.0.1"));

audit.AddServiceBusQueue("audit-log");
IResourceBuilder<AzureServiceBusTopicResource> auditEvents = audit.AddServiceBusTopic("audit-events");
auditEvents.AddServiceBusSubscription("archiver");

// RabbitMQ next to Service Bus: the management plugin gives the toolbox discovery and counts, the
// shovel plugins let it move messages. Aspire doesn't model queues or exchanges, so the
// playground declares its topology once the broker is ready.
IResourceBuilder<RabbitMQServerResource> rabbit = builder.AddRabbitMQ("rabbit")
    .WithManagementPlugin()
    .WithContainerFiles("/etc/rabbitmq", [
        new ContainerFile { Name = "enabled_plugins", Contents = "[rabbitmq_management,rabbitmq_prometheus,rabbitmq_shovel,rabbitmq_shovel_management]." },
    ])
    .OnResourceReady(async (resource, _, cancellationToken) =>
    {
        string? connectionString = await resource.ConnectionStringExpression.GetValueAsync(cancellationToken);
        await RabbitMqPlaygroundTopology.SeedAsync(connectionString!, cancellationToken);
    });

if (bool.TryParse(builder.Configuration["Toolbox:RunFromSource"], out bool runFromSource) && runFromSource)
{
    builder.AddDotnetProject("toolbox","../MessagingToolbox.Web/MessagingToolbox.Web.csproj")
        .WithMessagingToolboxConnection(messaging)
        .WithMessagingToolboxConnection(audit)
        .WithMessagingToolboxConnection(rabbit);
}
else
{
    builder.AddMessagingToolbox("toolbox", messaging)
        .WithMessagingToolboxConnection(audit)
        .WithMessagingToolboxConnection(rabbit);
}

builder.Build().Run();
