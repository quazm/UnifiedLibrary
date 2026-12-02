using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using Jellyfin.Plugin.UnifiedLibrary.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.UnifiedLibrary.Api;

[ApiController]
[Authorize]
[Route("Plugin/UnifiedLibrary")]
public class UnifiedLibraryController : ControllerBase
{
    private readonly UnifiedLibraryQueryService _queryService;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;

    public UnifiedLibraryController(
        UnifiedLibraryQueryService queryService,
        IUserManager userManager,
        ILibraryManager libraryManager)
    {
        _queryService = queryService;
        _userManager = userManager;
        _libraryManager = libraryManager;
    }

    [HttpGet("Items")]
    public ActionResult<QueryResult<BaseItemDto>> GetItems(
        [FromQuery] UnifiedItemsRequest request,
        [FromQuery] Guid? userId = null)
    {
        var resolvedUserId = userId ?? GetCurrentUserIdFromClaims();

        if (resolvedUserId == Guid.Empty)
            return Unauthorized("User ID is required.");

        var validationError = ValidateConfiguration();
        if (validationError is not null)
        {
            return BadRequest(new { Message = validationError });
        }

        var result = _queryService.GetItems(resolvedUserId, request);
        return Ok(result);
    }

    [HttpGet("Filters")]
    public ActionResult GetFilters([FromQuery] Guid? userId = null)
    {
        var resolvedUserId = (userId.HasValue && userId.Value != Guid.Empty)
            ? userId.Value
            : GetCurrentUserIdFromClaims();

        if (resolvedUserId == Guid.Empty)
            return Unauthorized();

        var validationError = ValidateConfiguration();
        if (validationError is not null)
        {
            return Ok(new { Years = Array.Empty<int>(), Genres = Array.Empty<string>(), Error = validationError });
        }

        var config = Plugin.Instance!.Configuration;
        var user = _userManager.GetUserById(resolvedUserId);
        if (user == null)
            return Ok(new { Years = Array.Empty<int>(), Genres = Array.Empty<string>() });

        var libraryIds = GetValidLibraryGuids(config.IncludedLibraryIds);

        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            TopParentIds = libraryIds,
            IncludeItemTypes = config.IncludedItemTypes,
            IsVirtualItem = false
        };

        var result = _libraryManager.GetItemsResult(query);
        if (result.TotalRecordCount == 0)
        {
            query.TopParentIds = [];
            query.AncestorIds = libraryIds;
            result = _libraryManager.GetItemsResult(query);
        }

        var years = result.Items
            .Select(i => i.ProductionYear)
            .Where(y => y.HasValue)
            .Select(y => y!.Value)
            .Distinct()
            .OrderByDescending(y => y)
            .ToArray();

        var genres = result.Items
            .SelectMany(i => i.Genres ?? Array.Empty<string>())
            .Where(g => !string.IsNullOrWhiteSpace(g))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return Ok(new { Years = years, Genres = genres });
    }

    [HttpGet("Config")]
    [AllowAnonymous]
    public ActionResult GetConfig()
    {
        var plugin = Plugin.Instance;
        var config = plugin?.Configuration;
        if (plugin == null || config == null)
        {
            return Ok(new
            {
                PageSize = 100,
                IsConfigured = false,
                ErrorMessage = "Плагин Unified Library не инициализирован."
            });
        }

        var validationError = ValidateConfiguration();

        var availableLibraries = _libraryManager.GetVirtualFolders()
            .Select(vf => new
            {
                Name = vf.Name,
                Id = vf.ItemId,
                CollectionType = vf.CollectionType?.ToString() ?? "mixed"
            })
            .ToArray();

        return Ok(new
        {
            PageSize = config.DefaultPageSize,
            IsConfigured = validationError is null,
            ErrorMessage = validationError,
            ConfigPath = plugin.ConfigurationFilePath,
            AvailableLibraries = availableLibraries
        });
    }

    [HttpGet("NavScript")]
    [AllowAnonymous]
    public ActionResult GetNavScript()
    {
        var assembly = typeof(Plugin).Assembly;
        var resourceName = $"{typeof(Plugin).Namespace}.Web.navInjection.js";
        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
            return NotFound();

        using var reader = new StreamReader(stream);
        var js = reader.ReadToEnd();
        return Content(js, "application/javascript");
    }

    [HttpGet("Page")]
    [AllowAnonymous]
    public ActionResult GetPage()
    {
        var plugin = Plugin.Instance;
        if (plugin == null)
            return NotFound("Plugin not loaded");

        var pluginPath = plugin.DataFolderPath;
        var htmlPath = Path.Combine(pluginPath, "unifiedPage.external.html");

        if (!System.IO.File.Exists(htmlPath))
            return NotFound("External HTML file not found: " + htmlPath);

        var html = System.IO.File.ReadAllText(htmlPath);
        return Content(html, "text/html");
    }

    private string? ValidateConfiguration()
    {
        var plugin = Plugin.Instance;
        var config = plugin?.Configuration;
        if (plugin is null || config is null)
            return "Конфигурация плагина не загружена.";

        if (!config.Enabled)
            return $"Плагин отключён в конфигурации (<Enabled>false</Enabled>). Файл: {plugin.ConfigurationFilePath}";

        if (config.IncludedLibraryIds is null || config.IncludedLibraryIds.Length == 0)
            return $"В конфигурации не указаны библиотеки (IncludedLibraryIds пуст). Добавьте GUID библиотек в файл: {plugin.ConfigurationFilePath}";

        var validGuids = GetValidLibraryGuids(config.IncludedLibraryIds);
        if (validGuids.Length == 0)
            return $"В конфигурации не найдено ни одного валидного GUID библиотеки (проверьте формат и замените нулевую заглушку). Файл: {plugin.ConfigurationFilePath}";

        // Проверяем, что хотя бы один из указанных GUID реально существует в базе Jellyfin
        var existingLibrariesCount = validGuids.Count(id => _libraryManager.GetItemById(id) is not null);
        if (existingLibrariesCount == 0)
            return $"Указанные в конфигурации GUID библиотек не найдены в Jellyfin (возможно, они изменились после обновления сервера). Обновите их в файле: {plugin.ConfigurationFilePath}";

        return null;
    }

    private static Guid[] GetValidLibraryGuids(string[]? rawIds)
    {
        if (rawIds is null || rawIds.Length == 0)
            return [];

        return rawIds
            .Select(id => Guid.TryParse(id?.Trim(), out var parsed) ? parsed : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .Distinct()
            .ToArray();
    }

    private Guid GetCurrentUserIdFromClaims()
    {
        var userIdClaim = User.FindFirst("userid")?.Value
                       ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                       ?? User.FindFirst("sub")?.Value
                       ?? User.FindFirst("Jellyfin-UserId")?.Value;

        if (string.IsNullOrWhiteSpace(userIdClaim))
            return Guid.Empty;

        return Guid.TryParse(userIdClaim, out var userId) ? userId : Guid.Empty;
    }
}