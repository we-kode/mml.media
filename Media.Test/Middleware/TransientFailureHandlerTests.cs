using Media.API.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using RabbitMQ.Client.Exceptions;
using Rebus.Exceptions;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Middleware;

public class TransientFailureHandlerTests
{
  private static PostgresException Postgres(string sqlState) => new("message", "FATAL", "FATAL", sqlState);

  public static TheoryData<Exception> TransientFailures() =>
  [
    new InvalidOperationException("wrapped", Postgres("57P01")),
    Postgres("57P03"),
    Postgres("08006"),
    new RetryLimitExceededException("retries exceeded"),
    new BrokerUnreachableException(new Exception("refused")),
    new RebusApplicationException(new BrokerUnreachableException(new Exception("refused")), "subscribe failed"),
    new NpgsqlException("connection refused", new System.Net.Sockets.SocketException()),
    new AggregateException(new RetryLimitExceededException("retries exceeded")),
  ];

  public static TheoryData<Exception> OtherFailures() =>
  [
    new ArgumentException("invalid"),
    Postgres("23505"),
    new InvalidOperationException("wrapped", Postgres("23505")),
    new TimeoutException("other timeout"),
  ];

  [Theory]
  [MemberData(nameof(TransientFailures))]
  public void IsTransient_DetectsUnavailableInfrastructure(Exception exception)
  {
    Assert.True(TransientFailureHandler.IsTransient(exception));
  }

  [Theory]
  [MemberData(nameof(OtherFailures))]
  public void IsTransient_IgnoresOtherFailures(Exception exception)
  {
    Assert.False(TransientFailureHandler.IsTransient(exception));
  }

  [Fact]
  public async Task Invoke_AnswersTransientFailureWith503()
  {
    var context = new DefaultHttpContext();

    await Handler(new InvalidOperationException("wrapped", Postgres("57P01"))).Invoke(context);

    Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    Assert.Equal("5", context.Response.Headers.RetryAfter.ToString());
  }

  [Fact]
  public async Task Invoke_RethrowsOtherFailures()
  {
    var exception = new ArgumentException("invalid");

    var thrown = await Assert.ThrowsAsync<ArgumentException>(() => Handler(exception).Invoke(new DefaultHttpContext()));

    Assert.Same(exception, thrown);
  }

  [Fact]
  public async Task Invoke_PassesSuccessfulRequests()
  {
    var context = new DefaultHttpContext();

    await new TransientFailureHandler(_ => Task.CompletedTask, NullLogger<TransientFailureHandler>.Instance).Invoke(context);

    Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
  }

  private static TransientFailureHandler Handler(Exception exception) =>
    new(_ => throw exception, NullLogger<TransientFailureHandler>.Instance);
}
