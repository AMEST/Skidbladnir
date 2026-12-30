using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Skidbladnir.Modules.Tests
{
    public class ModuleRuntimeTests
    {
        [Fact]
        public void GetModulesRecursivelyReturnsDependenciesBeforeDependents()
        {
            var modules = ModuleExtensions.GetModulesRecursively(typeof(FirstModule));

            var types = modules.Select(m => m.GetType()).ToList();
            Assert.True(types.IndexOf(typeof(DependedModuleA)) < types.IndexOf(typeof(TestModuleA)));
            Assert.True(types.IndexOf(typeof(TestModuleA)) < types.IndexOf(typeof(ModuleWithDupes)));
            Assert.True(types.IndexOf(typeof(ModuleWithRegistration)) < types.IndexOf(typeof(FirstModule)));
            Assert.Equal(typeof(FirstModule), types[^1]);
        }

        [Fact]
        public void GetModulesRecursivelyDetectsCycles()
        {
            var exception = Assert.Throws<ModuleInitializeException>(
                () => ModuleExtensions.GetModulesRecursively(typeof(CyclicModuleA)));

            Assert.Contains("циклическая", exception.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ModuleRunnerStartsInOrderAndStopsInReverseOrder()
        {
            var order = new List<string>();
            var modules = new Module[]
            {
                new RecordingRunnableModule("first", order),
                new RecordingRunnableModule("second", order)
            };
            var runner = new ModuleRunner(new ServiceProviderStub(), modules, NullLogger<ModuleRunner>.Instance);

            await runner.StartAsync(CancellationToken.None);
            await runner.StopAsync(CancellationToken.None);

            Assert.Equal(new[] { "start:first", "start:second", "stop:second", "stop:first" }, order);
        }

        [Fact]
        public async Task ModuleRunnerContinuesWhenModuleFailsToStart()
        {
            var order = new List<string>();
            var logger = new RecordingLogger();
            var modules = new Module[]
            {
                new FailingStartModule(),
                new RecordingRunnableModule("after-failure", order)
            };
            var runner = new ModuleRunner(new ServiceProviderStub(), modules,
                new ModuleRunnerLogger(logger));

            await runner.StartAsync(CancellationToken.None);

            Assert.Contains("start:after-failure", order);
            Assert.Contains(logger.Errors, e => e.Contains(nameof(FailingStartModule)));
        }

        [Fact]
        public async Task BackgroundModuleLogsFaultAndCanRestart()
        {
            var logger = new RecordingLogger();
            var provider = new LoggerServiceProvider(logger);
            var module = new FailingBackgroundModule();

            await module.StartAsync(provider);
            await WaitUntilAsync(() => logger.Errors.Any(e => e.Contains("boom")));

            Assert.Equal(1, module.Runs);
            await module.StartAsync(provider);
            await WaitUntilAsync(() => module.Runs == 2);
            await module.StopAsync();

            Assert.True(module.Runs == 2);
        }

        [Fact]
        public async Task BackgroundModuleStopCancelsLongRunningWork()
        {
            var module = new WaitingBackgroundModule();
            await module.StartAsync(new ServiceProviderStub());
            await WaitUntilAsync(() => module.Started);

            await module.StopAsync();

            Assert.True(module.WasCancelled);
        }

        [Fact]
        public async Task ScheduledModuleSurvivesExecutionExceptionAndStops()
        {
            var logger = new RecordingLogger();
            var module = new FailingOnceScheduledModule();
            await module.StartAsync(new LoggerServiceProvider(logger));

            await module.SecondExecution.WaitAsync(TimeSpan.FromSeconds(5),
                TestContext.Current.CancellationToken);
            await module.StopAsync();

            Assert.True(module.Executions >= 2);
            Assert.Contains(logger.Errors, e => e.Contains("scheduled boom"));
        }

        [Fact]
        public async Task ScheduledModuleRejectsInvalidCronExpression()
        {
            var module = new InvalidCronModule();

            await Assert.ThrowsAnyAsync<Exception>(() => module.StartAsync(new ServiceProviderStub()));
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline)
                    throw new TimeoutException("Condition was not met in time");
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
        }

        private sealed class RecordingRunnableModule : RunnableModule
        {
            private readonly string _name;
            private readonly List<string> _order;

            public RecordingRunnableModule(string name, List<string> order)
            {
                _name = name;
                _order = order;
            }

            public override Task StartAsync(IServiceProvider provider, CancellationToken cancellationToken)
            {
                _order.Add($"start:{_name}");
                return Task.CompletedTask;
            }

            public override Task StopAsync(CancellationToken cancellationToken)
            {
                _order.Add($"stop:{_name}");
                return Task.CompletedTask;
            }
        }

        private sealed class FailingStartModule : RunnableModule
        {
            public override Task StartAsync(IServiceProvider provider, CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("start failure");
            }
        }

        private sealed class FailingBackgroundModule : BackgroundModule
        {
            public int Runs { get; private set; }

            public override async Task ExecuteAsync(IServiceProvider provider,
                CancellationToken cancellationToken = default)
            {
                Runs++;
                await Task.Yield();
                throw new InvalidOperationException("boom");
            }
        }

        private sealed class WaitingBackgroundModule : BackgroundModule
        {
            public bool Started { get; private set; }
            public bool WasCancelled { get; private set; }

            public override async Task ExecuteAsync(IServiceProvider provider,
                CancellationToken cancellationToken = default)
            {
                Started = true;
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    WasCancelled = true;
                    throw;
                }
            }
        }

        private sealed class FailingOnceScheduledModule : ScheduledModule
        {
            private readonly TaskCompletionSource _secondExecution =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _executions;

            public override string CronExpression => "* * * * * *";

            public int Executions => Volatile.Read(ref _executions);

            public Task SecondExecution => _secondExecution.Task;

            public override Task ExecuteAsync(IServiceProvider provider,
                CancellationToken cancellationToken = default)
            {
                var current = Interlocked.Increment(ref _executions);
                if (current == 1)
                    throw new InvalidOperationException("scheduled boom");
                _secondExecution.TrySetResult();
                return Task.CompletedTask;
            }
        }

        private sealed class InvalidCronModule : ScheduledModule
        {
            public override string CronExpression => "not a cron expression";

            public override Task ExecuteAsync(IServiceProvider provider,
                CancellationToken cancellationToken = default) => Task.CompletedTask;
        }

        private sealed class CyclicModuleA : Module
        {
            public override Type[] DependsModules => new[] { typeof(CyclicModuleB) };
        }

        private sealed class CyclicModuleB : Module
        {
            public override Type[] DependsModules => new[] { typeof(CyclicModuleA) };
        }

        private sealed class ServiceProviderStub : IServiceProvider
        {
            public object GetService(Type serviceType) => null;
        }

        private sealed class LoggerServiceProvider : IServiceProvider
        {
            private readonly RecordingLogger _logger;

            public LoggerServiceProvider(RecordingLogger logger)
            {
                _logger = logger;
            }

            public object GetService(Type serviceType) =>
                serviceType == typeof(ILoggerFactory) ? new RecordingLoggerFactory(_logger) : null;
        }

        private sealed class RecordingLoggerFactory : ILoggerFactory
        {
            private readonly RecordingLogger _logger;

            public RecordingLoggerFactory(RecordingLogger logger)
            {
                _logger = logger;
            }

            public void Dispose()
            {
            }

            public ILogger CreateLogger(string categoryName) => _logger;

            public void AddProvider(ILoggerProvider provider)
            {
            }
        }

        private sealed class RecordingLogger : ILogger
        {
            public List<string> Errors { get; } = new();

            public IDisposable BeginScope<TState>(TState state) => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
                Func<TState, Exception, string> formatter)
            {
                if (logLevel >= LogLevel.Error)
                    Errors.Add($"{formatter(state, exception)} {exception?.Message}");
            }
        }

        private sealed class ModuleRunnerLogger : ILogger<ModuleRunner>
        {
            private readonly RecordingLogger _logger;

            public ModuleRunnerLogger(RecordingLogger logger)
            {
                _logger = logger;
            }

            public IDisposable BeginScope<TState>(TState state) => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception,
                Func<TState, Exception, string> formatter)
            {
                if (logLevel >= LogLevel.Error)
                    _logger.Errors.Add($"{formatter(state, exception)} {exception?.Message}");
            }
        }
    }
}
