using Microsoft.Extensions.DependencyInjection;
using Rldc.Engine.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;

namespace Rldc.Engine.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddRldcEngine(this IServiceCollection services)
        {
            // Register the RldcHandler as a singleton
            services.AddSingleton<IRldcHandler, RldcHandler>();
            // Register the RldcMapper as a singleton
            services.AddSingleton(typeof(IRldcMapper<>), typeof(RldcMapper<>));
            // Register the RldcProcessor as a singleton
            services.AddSingleton(typeof(IRldcProcessor<>), typeof(RldcProcessor<>));
            return services;
        }
    }
}
