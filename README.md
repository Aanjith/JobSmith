# JobSmith

A small background job system for .NET 10. An API accepts jobs, a dispatcher publishes them to
RabbitMQ, and workers run them. Job state lives in PostgreSQL.

```mermaid
flowchart LR
    Client -->|POST /jobs| Api
    Client -->|"GET /jobs/{id}"| Api
    Api -->|insert Pending job| Db[(PostgreSQL)]
    subgraph Worker
        Dispatcher
        Consumer --> Handler[IJobHandler]
    end
    Dispatcher -->|read pending jobs| Db
    Dispatcher -->|publish job id| Queue[[RabbitMQ]]
    Queue --> Consumer
    Consumer -->|claim job, store result| Db
```

## How it works

1. `POST /jobs` stores a `Pending` job and returns `202 Accepted` with its URL.
2. The **dispatcher** looks for pending jobs every second and publishes their ids. The jobs table acts
   as a transactional outbox, so an accepted job survives a RabbitMQ outage.
3. A **consumer** claims the job by moving it from `Pending` to `Processing`, runs the handler for its
   type, and stores `Completed` or `Failed`.

| Problem | What happens |
|---|---|
| The queue delivers a message twice | Only one delivery can claim the job. The other is ignored. |
| A handler throws | The job is retried with exponential backoff, up to `MaxAttempts`. |
| A payload is invalid | The job fails at once, because a retry cannot help. |
| A worker crashes during a job | The job is recovered after `Timeout` + `StaleGracePeriod`. |
| RabbitMQ is down | Jobs stay `Pending` and are published when it returns. |
| A message is malformed | It moves to the `jobsmith.jobs.dead` queue. |

Claims use optimistic concurrency on PostgreSQL's `xmin` row version. A job can still run more than
once if a worker crashes after the work but before saving the result, so handlers should be
idempotent. The job id stays the same across attempts and can be used as an idempotency key.

## Structure

| Project | Responsibility | Depends on |
|---|---|---|
| `JobSmith.Domain` | `Job`, `JobStatus` and the allowed transitions | nothing |
| `JobSmith.Application` | Use cases, handlers and the interfaces they need | Domain |
| `JobSmith.Infrastructure` | EF Core, PostgreSQL and RabbitMQ implementations | Application |
| `JobSmith.Api` | HTTP endpoints | Application, Infrastructure |
| `JobSmith.Worker` | Dispatcher and consumer processes | Application, Infrastructure |

Architecture tests enforce these rules.

## Run it

### With Docker

```bash
docker compose up --build
```

The API listens on http://localhost:8080.

### Without Docker

You need the .NET 10 SDK, PostgreSQL and RabbitMQ on their default ports. Create the database once,
as a PostgreSQL superuser:

```sql
CREATE ROLE jobsmith LOGIN CREATEDB PASSWORD 'jobsmith';
CREATE DATABASE jobsmith OWNER jobsmith;
```

Then start each process in its own terminal. The API creates the tables on startup.

```bash
dotnet run --project src/JobSmith.Api      # http://localhost:5171
dotnet run --project src/JobSmith.Worker
```

### Try it

```bash
curl -i http://localhost:5171/jobs -H "Content-Type: application/json" \
  -d '{"type":"generate-report","payload":{"title":"Weekly report","lines":["12 jobs completed"]}}'
```

Follow the `Location` header to see the job's status. More requests are in
[JobSmith.Api.http](src/JobSmith.Api/JobSmith.Api.http).

There is also a [Postman collection](postman/JobSmith.postman_collection.json). Set its `baseUrl` variable to
match how you run the API.

## Add a job type

1. Create a handler in `JobSmith.Application/Handlers`:

   ```csharp
   public sealed record ResizeImagePayload(string Path, int Width);

   public sealed class ResizeImageHandler : JobHandler<ResizeImagePayload>
   {
       public override string JobType => "resize-image";

       protected override Task HandleAsync(
           ResizeImagePayload payload, JobContext context, CancellationToken cancellationToken) => ...;
   }
   ```

2. Register it in `ApplicationServices.cs`.

The API, dispatcher and consumer do not change.

## Tests

```bash
dotnet test tests/JobSmith.UnitTests
dotnet test tests/JobSmith.IntegrationTests   # needs PostgreSQL and RabbitMQ
```

Integration tests create a temporary database and queue and remove them afterwards. Set
`JOBSMITH_TEST_POSTGRES` and `JOBSMITH_TEST_RABBITMQ` to use other servers.

## Limitations

The API has no authentication, and the credentials in this repository are for local use only.
The sample `send-email` job writes a log line instead of sending an email.

## License

[MIT](LICENSE)
