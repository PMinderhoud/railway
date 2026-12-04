using Microsoft.Extensions.DependencyInjection;

namespace Railway.AspNetCore;

/// <summary>Sets up the app's JSON for <see cref="Optional{T}"/> request and response bodies.</summary>
public static class OptionalJsonServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Applies <c>WithOptionalSupport()</c> to the JSON options of minimal APIs and of MVC controllers, so an
        /// <see cref="Unset"/> property is left out of a response instead of failing. Reading a request needs nothing extra.
        /// It runs after the app's own configuration, so call it anywhere, also before adding a
        /// <c>JsonSerializerContext</c> to the options.
        /// </summary>
        /// <returns>The services, for chaining.</returns>
        /// <example>
        /// <code>
        /// builder.Services.AddOptionalJson();
        ///
        /// app.MapPatch("/contacts/{id:guid}", (Guid id, ContactPatch patch, ContactService contacts) =>
        ///     contacts.UpdateAsync(id, patch).ToHttpResult());
        /// </code>
        /// </example>
        public IServiceCollection AddOptionalJson()
        {
            ArgumentNullException.ThrowIfNull(services);
            services.PostConfigure<Microsoft.AspNetCore.Http.Json.JsonOptions>(
                options => options.SerializerOptions.WithOptionalSupport());
            services.PostConfigure<Microsoft.AspNetCore.Mvc.JsonOptions>(
                options => options.JsonSerializerOptions.WithOptionalSupport());
            return services;
        }
    }
}
