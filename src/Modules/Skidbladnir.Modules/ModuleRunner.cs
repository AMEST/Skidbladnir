using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Skidbladnir.Modules
{
    public class ModuleRunner : IHostedService
    {
        private readonly IServiceProvider _provider;
        private readonly IEnumerable<Module> _modules;
        private readonly ILogger<ModuleRunner> _logger;
        private readonly List<RunnableModule> _startedModules = new();

        public ModuleRunner(IServiceProvider provider, IEnumerable<Module> modules, ILogger<ModuleRunner> logger)
        {
            _provider = provider;
            _modules = modules;
            _logger = logger;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            _startedModules.Clear();
            foreach (var module in _modules.OfType<RunnableModule>())
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await module.StartAsync(_provider, cancellationToken).ConfigureAwait(false);
                    _startedModules.Add(module);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Fail to start module {Module}", module.GetType());
                }
            }
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            var modulesToStop = _startedModules.Count > 0
                ? _startedModules.AsEnumerable().Reverse()
                : _modules.OfType<RunnableModule>().Reverse();
            foreach (var module in modulesToStop)
            {
                try
                {
                    await module.StopAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Fail to stop module {Module}", module.GetType());
                }
            }

            _startedModules.Clear();
        }
    }
}
