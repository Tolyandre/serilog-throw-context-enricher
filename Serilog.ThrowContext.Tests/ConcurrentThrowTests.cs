using Serilog.Context;
using Serilog.Core.Enrichers;
using Serilog.Events;
using Serilog.ThrowContext.Tests.Support;
using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Xunit;

namespace Serilog.ThrowContext.Tests
{
    public class ConcurrentThrowTests
    {
        private const int ThreadCount = 8;

        private LogEvent _lastEvent = null;
        private readonly ILogger _log;

        public ConcurrentThrowTests()
        {
            ThrowContextEnricher.EnsureInitialized();

            _log = new LoggerConfiguration()
              .Enrich.FromLogContext()
              .WriteTo.Sink(new DelegatingSink(e => _lastEvent = e))
              .CreateLogger();
        }

        [Fact]
        public void SameExceptionThrownOnSeveralThreadsCapturesEveryContext()
        {
            for (int round = 0; round < 1000; round++)
            {
                var exception = new ApplicationException();
                var dispatchInfo = ExceptionDispatchInfo.Capture(exception);

                using (var start = new Barrier(ThreadCount))
                {
                    var threads = Enumerable.Range(0, ThreadCount)
                        .Select(number => new Thread(() =>
                        {
                            using (LogContext.Push(new PropertyEnricher("Thread" + number, number)))
                            {
                                start.SignalAndWait();

                                try
                                {
                                    dispatchInfo.Throw();
                                }
                                catch (ApplicationException)
                                {
                                }
                            }
                        }))
                        .ToList();

                    threads.ForEach(thread => thread.Start());
                    threads.ForEach(thread => thread.Join());
                }

                using (LogContext.Push(new ThrowContextEnricher()))
                    _log.Information(exception, "Unit test");

                for (int number = 0; number < ThreadCount; number++)
                    Assert.Equal(number, _lastEvent.Properties["Thread" + number].LiteralValue());
            }
        }
    }
}
