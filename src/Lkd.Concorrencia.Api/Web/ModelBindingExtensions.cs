using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Lkd.Concorrencia.Api.Web;

public static class ModelBindingExtensions
{
    /// <summary>O que este repo ajusta no 400 do MVC: o nome das chaves e o formato (post #6).</summary>
    public static IServiceCollection AddLkdModelBinding(this IServiceCollection services)
    {
        // Chaves com o nome JSON ("name") e não o do C# ("Name").
        services.Configure<MvcOptions>(options =>
            options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider()));

        // O 400 do [ApiController] já vem pronto; a fábrica só ajusta detalhes.
        services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = InvalidModelStateResponse.Create);

        return services;
    }
}
