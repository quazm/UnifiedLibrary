using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.UnifiedLibrary.Api;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.UnifiedLibrary.Services;

public class UnifiedLibraryQueryService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger<UnifiedLibraryQueryService> _logger;

    public UnifiedLibraryQueryService(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IDtoService dtoService,
        ILogger<UnifiedLibraryQueryService> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _dtoService = dtoService;
        _logger = logger;
    }

    public QueryResult<BaseItemDto> GetItems(Guid userId, UnifiedItemsRequest request)
    {
        var config = Plugin.Instance?.Configuration;
        if (config is null || !config.Enabled || config.IncludedLibraryIds.Length == 0)
            return new QueryResult<BaseItemDto>();

        var user = _userManager.GetUserById(userId);
        if (user is null)
            return new QueryResult<BaseItemDto>();

        var libraryIds = config.IncludedLibraryIds
            .Select(id => Guid.TryParse(id?.Trim(), out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .Distinct()
            .ToArray();

        if (libraryIds.Length == 0)
        {
            _logger.LogWarning("UnifiedLibrary: Не указаны валидные GUID библиотек.");
            return new QueryResult<BaseItemDto>();
        }

        var dtoOptions = new DtoOptions
        {
            EnableUserData = true,
            EnableImages = true
        };

        if (!string.IsNullOrWhiteSpace(request.Fields))
        {
            var fieldStrings = request.Fields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var parsedFields = new List<ItemFields>(fieldStrings.Length);
            foreach (var fieldStr in fieldStrings)
            {
                if (Enum.TryParse<ItemFields>(fieldStr, true, out var f))
                {
                    parsedFields.Add(f);
                }
            }
            dtoOptions.Fields = parsedFields.ToArray();
        }
        else
        {
            dtoOptions.Fields =
            [
                ItemFields.PrimaryImageAspectRatio,
                ItemFields.MediaSourceCount,
                ItemFields.SortName,
                ItemFields.DateCreated,
                ItemFields.Overview
            ];
        }

        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            TopParentIds = libraryIds,
            IncludeItemTypes = config.IncludedItemTypes,
            StartIndex = request.StartIndex,
            Limit = request.Limit > 0 ? request.Limit : config.DefaultPageSize,
            EnableTotalRecordCount = true,
            DtoOptions = dtoOptions,
            IsVirtualItem = false
        };

        if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            query.SearchTerm = request.SearchTerm;
        if (!string.IsNullOrWhiteSpace(request.NameStartsWith))
            query.NameStartsWith = request.NameStartsWith;
        if (!string.IsNullOrWhiteSpace(request.NameLessThan))
            query.NameLessThan = request.NameLessThan;
        if (request.Genres is { Length: > 0 })
            query.Genres = request.Genres;
        if (request.Years is { Length: > 0 })
            query.Years = request.Years;
        if (request.IsFavorite.HasValue)
            query.IsFavorite = request.IsFavorite.Value;

        if (request.IsPlayed == true)
            query.IsPlayed = true;
        else if (request.IsUnplayed == true)
            query.IsPlayed = false;

        var sortOrder = Enum.TryParse<SortOrder>(request.SortOrder, true, out var parsedOrder)
            ? parsedOrder
            : SortOrder.Ascending;

        // Поддержка составной сортировки вида "SortName,ProductionYear"
        var orderByList = new List<(ItemSortBy, SortOrder)>();
        if (!string.IsNullOrWhiteSpace(request.SortBy))
        {
            foreach (var s in request.SortBy.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Enum.TryParse<ItemSortBy>(s, true, out var parsedSort))
                {
                    orderByList.Add((parsedSort, sortOrder));
                }
            }
        }

        if (orderByList.Count == 0)
        {
            orderByList.Add((ItemSortBy.SortName, sortOrder));
        }

        query.OrderBy = orderByList.ToArray();

        var result = _libraryManager.GetItemsResult(query);
        if (result.TotalRecordCount == 0)
        {
            query.TopParentIds = [];
            query.AncestorIds = libraryIds;
            result = _libraryManager.GetItemsResult(query);
        }

        var dtos = _dtoService.GetBaseItemDtos(result.Items, dtoOptions, user);

        return new QueryResult<BaseItemDto>
        {
            Items = dtos,
            TotalRecordCount = result.TotalRecordCount,
            StartIndex = request.StartIndex
        };
    }
}