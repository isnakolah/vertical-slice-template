using Microsoft.Extensions.DependencyInjection.Extensions;

namespace VerticalSlice.Kernel;

/// <summary>Registers what the kernel itself needs. Every app calls it once, at startup.</summary>
public static class KernelServices
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// The kernel's own services. An app's generated registrations only cover the app's own types, so the kernel
        /// registers what it brings: the fallback exception handler and the clock. Each is added with TryAdd, so an app
        /// that registers its own first keeps it.
        /// </summary>
        public IServiceCollection AddVerticalSliceKernel()
        {
            services.TryAddSingleton<IExceptionHandler<Exception>, GeneralExceptionHandler>();
            services.TryAddScoped<IDateTimeService, UtcNowService>();

            return services;
        }
    }
}
