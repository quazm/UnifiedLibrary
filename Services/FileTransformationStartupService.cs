using System;
using System.Linq;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.UnifiedLibrary.Services;

public class FileTransformationStartupService : IHostedService
{
    private readonly ILogger<FileTransformationStartupService> _logger;

    public FileTransformationStartupService(ILogger<FileTransformationStartupService> logger)
    {
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var ftAssembly = AssemblyLoadContext.All
                .SelectMany(x => x.Assemblies)
                .FirstOrDefault(x => x.FullName?.Contains(".FileTransformation", StringComparison.OrdinalIgnoreCase) ?? false);

            if (ftAssembly is null)
            {
                _logger.LogWarning("UnifiedLibrary: Плагин FileTransformation не найден.");
                return Task.CompletedTask;
            }

            var pluginInterfaceType = ftAssembly.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface");
            var registerMethod = pluginInterfaceType?.GetMethod("RegisterTransformation");

            if (registerMethod is null)
            {
                _logger.LogWarning("UnifiedLibrary: Метод PluginInterface.RegisterTransformation не найден.");
                return Task.CompletedTask;
            }

            var jObjectType = registerMethod.GetParameters()[0].ParameterType;
            var parseMethod = jObjectType.GetMethod("Parse", new[] { typeof(string) });

            var json = $$"""
            {
              "id": "AB354BE7-B44D-4C55-A548-E820558F19DA",
              "fileNamePattern": "(^|/)index\\.html$",
              "callbackAssembly": "{{typeof(FileTransformationStartupService).Assembly.FullName}}",
              "callbackClass": "{{typeof(FileTransformationStartupService).FullName}}",
              "callbackMethod": "{{nameof(TransformIndexHtml)}}"
            }
            """;

            var payload = parseMethod!.Invoke(null, new object[] { json });
            registerMethod.Invoke(null, new[] { payload });

            _logger.LogInformation("UnifiedLibrary: Трансформация index.html успешно зарегистрирована в FileTransformation.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "UnifiedLibrary: Ошибка при регистрации трансформации в FileTransformation.");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public static string TransformIndexHtml(dynamic data)
    {
        string contents = (string?)data["contents"] ?? string.Empty;
        const string scriptTag = "<script src=\"/Plugin/UnifiedLibrary/NavScript\"></script>";

        if (contents.Contains(scriptTag, StringComparison.OrdinalIgnoreCase))
        {
            return contents;
        }

        const string closingBody = "</body>";
        var idx = contents.LastIndexOf(closingBody, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            return contents.Insert(idx, $"    {scriptTag}\n");
        }

        // Если это не HTML-страница (нет </body>), ничего не меняем
        return contents;
    }
}