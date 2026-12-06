using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using Vintagestory.API.Common;

namespace RequirementLib
{
    public enum IntegrationState
    {
        Available,
        MissingMod,
        VersionTooLow,
        InvalidModVersion,
        WaitingForService,
        Initializing,
        Initialized,
        Failed,
        Cancelled,
        VersionTooHigh
    }

    public sealed record IntegrationStatus(IntegrationState State, string ModId, string? EnabledVersion, string? MinimumVersion, string Message)
    {
        public string? MaximumVersionExclusive { get; init; }
    }

    /// <summary>A single integration registration. Dispose it to cancel a pending service callback.</summary>
    public sealed class IntegrationRegistration : IDisposable
    {
        public IntegrationStatus Status { get; private set; }

        private readonly string _ownerModId;
        private Action<object>? _initializeService;

        internal IntegrationRegistration(string ownerModId, IntegrationStatus status)
        {
            _ownerModId = ownerModId;
            Status = status;
        }

        public void Dispose()
        {
            if (Status.State == IntegrationState.WaitingForService)
            {
                _initializeService = null;
                Update(IntegrationState.Cancelled, "The service registration was cancelled.");
            }
        }

        internal void WaitForService(string serviceName, Action<object> initialize)
        {
            _initializeService = initialize;
            Update(IntegrationState.WaitingForService, $"Waiting for service '{serviceName}'.");
        }

        internal void ResolveService(object service, ILogger logger)
        {
            if (_initializeService is { } initialize)
            {
                _initializeService = null;
                Run(() => initialize(service), logger);
            }
        }

        internal void Run(Action initialize, ILogger logger)
        {
            Update(IntegrationState.Initializing, "The integration is initializing.");
            try
            {
                initialize();
                Update(IntegrationState.Initialized, "The integration initialized.");
            }
            catch (Exception exception)
            {
                Update(IntegrationState.Failed, exception.Message);
                logger.Error($"RequirementLib: integration owned by '{_ownerModId}' for '{Status.ModId}' failed. {exception}");
            }
        }

        private void Update(IntegrationState state, string message) => Status = Status with { State = state, Message = message };
    }

    /// <summary>Registers optional integrations on the game thread for the current client or server.</summary>
    public sealed class IntegrationRegistry
    {
        private readonly record struct ServiceKey(string ModId, string Name, Type Contract);
        private readonly ModRequirements _requirements;
        private readonly ILogger _logger;
        private readonly Dictionary<ServiceKey, object> _services = [];
        private readonly Dictionary<ServiceKey, List<IntegrationRegistration>> _waiting = [];
        private bool _disposed;

        internal IntegrationRegistry(ModRequirements requirements, ILogger logger)
        {
            _requirements = requirements;
            _logger = logger;
        }

        /// <summary>Checks whether a mod is enabled and its version is at least the specified minimum version.</summary>
        /// <returns>A status that tells you whether the mod is available and explains any failed check.</returns>
        public IntegrationStatus GetStatus(string modId, string? minimumVersion = null)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _requirements.GetStatus(modId, minimumVersion);
        }

        /// <summary>Checks whether a mod is enabled and its version is within the specified version range.</summary>
        /// <returns>A status that tells you whether the mod is available and explains any failed check.</returns>
        public IntegrationStatus GetStatusInRange(string modId, ModVersionRange range)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(range);
            return _requirements.GetStatusInRange(modId, range);
        }

        /// <summary>Looks up a service another mod has already shared.</summary>
        /// <remarks>Use the same mod ID, service name, and <typeparamref name="TService"/> type as the mod that shared it.</remarks>
        /// <returns><see langword="true"/> when <paramref name="service"/> is ready to use. Otherwise, this returns <see langword="false"/> and sets <paramref name="service"/> to <see langword="null"/>.</returns>
        public bool TryGetService<TService>(string modId, string serviceName, [NotNullWhen(true)] out TService? service) where TService : class
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentException.ThrowIfNullOrWhiteSpace(modId);
            ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
            bool found = _services.TryGetValue(new ServiceKey(modId, serviceName, typeof(TService)), out object? published);
            service = (TService?)published;
            return found;
        }

        /// <summary>Runs an input action if the input mod is enabled.</summary>
        /// <returns>A registration whose status tells you whether setup ran, was skipped, or failed.</returns>
        public IntegrationRegistration WhenAvailable(ModSystem owner, string modId, Action initialize) => WhenAvailable(owner, modId, null, initialize);

        /// <summary>Runs an input action if the input mod is enabled and meets the specified minimum version.</summary>
        /// <returns>A registration whose status tells you whether setup ran, was skipped, or failed.</returns>
        public IntegrationRegistration WhenAvailable(ModSystem owner, string modId, string? minimumVersion, Action initialize)
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentNullException.ThrowIfNull(initialize);
            IntegrationStatus status = GetStatus(modId, minimumVersion);
            return RunIfAvailable(owner, status, initialize);
        }

        /// <summary>Runs an input action if the input mod is enabled and is within the specified version range.</summary>
        /// <returns>A registration whose status tells you whether setup ran, was skipped, or failed.</returns>
        public IntegrationRegistration WhenAvailableInRange(ModSystem owner, string modId, ModVersionRange range, Action initialize)
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentNullException.ThrowIfNull(initialize);
            return RunIfAvailable(owner, GetStatusInRange(modId, range), initialize);
        }

        private IntegrationRegistration RunIfAvailable(ModSystem owner, IntegrationStatus status, Action initialize)
        {
            IntegrationRegistration registration = new(owner.Mod.Info.ModID, status);
            if (status.State == IntegrationState.Available)
            {
                registration.Run(initialize, _logger);
            }

            return registration;
        }

        /// <summary>Shares a ready-to-use service so other mods can use it.</summary>
        /// <remarks>The service is listed under your mod ID. Other mods look it up by the same name and type.
        /// Any other mods already waiting for this service run immediately after.</remarks>
        public void PublishService<TService>(ModSystem provider, string serviceName, TService service) where TService : class
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(provider);
            ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
            ArgumentNullException.ThrowIfNull(service);

            ServiceKey key = new(provider.Mod.Info.ModID, serviceName, typeof(TService));
            if (!_services.TryAdd(key, service))
            {
                throw new InvalidOperationException($"Mod '{key.ModId}' has already published service '{serviceName}' for '{key.Contract.FullName}'.");
            }

            if (_waiting.Remove(key, out List<IntegrationRegistration>? registrations))
            {
                foreach (IntegrationRegistration registration in registrations)
                {
                    registration.ResolveService(service, _logger);
                }
            }
        }

        /// <summary>Runs an input function if the input mod is within the specified version range when it makes its service available.</summary>
        /// <remarks>If the service is already available the action is run immediately. If the mod is disabled or below the minimum version the action is skipped.</remarks>
        /// <returns>A registration you can check to see if setup has run. Call <see cref="IntegrationRegistration.Dispose"/> to cancel setup while it is waiting.</returns>
        public IntegrationRegistration WhenServiceReady<TService>(ModSystem owner, string modId, string serviceName, string? minimumVersion, Action<TService> initialize) where TService : class
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
            ArgumentNullException.ThrowIfNull(initialize);
            IntegrationStatus status = GetStatus(modId, minimumVersion);
            IntegrationRegistration registration = new(owner.Mod.Info.ModID, status);
            if (status.State != IntegrationState.Available)
            {
                return registration;
            }

            ServiceKey key = new(modId, serviceName, typeof(TService));
            if (_services.TryGetValue(key, out object? service))
            {
                registration.Run(() => initialize((TService)service), _logger);
            }
            else
            {
                registration.WaitForService(serviceName, readyService => initialize((TService)readyService));
                if (!_waiting.TryGetValue(key, out List<IntegrationRegistration>? registrations))
                {
                    registrations = [];
                    _waiting.Add(key, registrations);
                }

                registrations.Add(registration);
            }

            return registration;
        }

        /// <summary>Runs an input function if the input mod makes its service available.</summary>
        /// <remarks>If the service is already available the action is run immediately. If the mod is disabled or below the minimum version the action is skipped.</remarks>
        /// <returns>A registration you can check to see if setup has run. Call <see cref="IntegrationRegistration.Dispose"/> to cancel setup while it is waiting.</returns>
        public IntegrationRegistration WhenServiceReady<TService>(ModSystem owner, string modId, string serviceName, Action<TService> initialize) where TService : class => WhenServiceReady(owner, modId, serviceName, null, initialize);

        internal void Close()
        {
            _disposed = true;
            foreach (List<IntegrationRegistration> registrations in _waiting.Values)
            {
                foreach (IntegrationRegistration registration in registrations)
                {
                    registration.Dispose();
                }
            }

            _waiting.Clear();
            _services.Clear();
        }
    }
}
