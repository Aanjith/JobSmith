namespace JobSmith.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string Uri { get; set; } = "amqp://guest:guest@localhost:5672/";

    public string QueueName { get; set; } = "jobsmith.jobs";

    public string DeadLetterQueueName => $"{QueueName}.dead";

    /// <summary>How many jobs one worker process runs at the same time.</summary>
    public ushort Concurrency { get; set; } = 4;
}
