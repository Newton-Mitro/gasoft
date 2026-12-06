using Finora.Application.Abstractions;
using Finora.Application.Inventory;

namespace Finora.Api.Endpoints;

public static class InventoryEndpoints
{
    public static IEndpointRouteBuilder MapInventoryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/items/{itemId:long}/image/{fileName}", (
            long itemId,
            string fileName,
            IWebHostEnvironment environment) =>
        {
            var image = ImageUpload.OpenRead(environment, "items", itemId.ToString(), fileName);
            return image.Stream is null || image.ContentType is null
                ? Results.NotFound()
                : Results.File(image.Stream, image.ContentType);
        })
        .AllowAnonymous()
        .WithName("GetItemImage");

        app.MapGet("/api/v1/units-of-measure", async (
            IInventoryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetUnitsOfMeasureAsync(cancellationToken)))
            .AllowAnonymous();

        var tenant = app.MapGroup("/api/v1")
            .RequireAuthorization()
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);
        tenant.MapGet("/item-categories", async (
            IInventoryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetCategoriesAsync(cancellationToken)));
        tenant.MapGet("/item-categories/page", async (
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            return Results.Ok(await service.GetCategoriesPageAsync(page, pageSize, cancellationToken));
        });
        tenant.MapGet("/item-categories/{categoryId:long}", async (
            long categoryId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            var category = await service.GetCategoryAsync(categoryId, cancellationToken);
            return category is null ? Results.NotFound(new { error = "Item category was not found." }) : Results.Ok(category);
        });
        tenant.MapPost("/item-categories", async (
            CreateItemCategoryRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var category = await service.CreateCategoryAsync(request, cancellationToken);
                return Results.Created($"/api/v1/item-categories/{category.Id}", category);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });
        tenant.MapPut("/item-categories/{categoryId:long}", async (
            long categoryId,
            UpdateItemCategoryRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var category = await service.UpdateCategoryAsync(categoryId, request, cancellationToken);
                return category is null ? Results.NotFound(new { error = "Item category was not found." }) : Results.Ok(category);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });
        tenant.MapGet("/items", async (
            IInventoryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetItemsAsync(cancellationToken)));
        tenant.MapGet("/items/page", async (
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            return Results.Ok(await service.GetItemsPageAsync(page, pageSize, cancellationToken));
        });
        tenant.MapGet("/items/{itemId:long}", async (
            long itemId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            var item = await service.GetItemAsync(itemId, cancellationToken);
            return item is null ? Results.NotFound(new { error = "Item was not found." }) : Results.Ok(item);
        });
        tenant.MapPost("/items", async (
            CreateItemRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var item = await service.CreateItemAsync(request, cancellationToken);
                return Results.Created($"/api/v1/items/{item.Id}", item);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });
        tenant.MapPut("/items/{itemId:long}", async (
            long itemId,
            UpdateItemRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var item = await service.UpdateItemAsync(itemId, request, cancellationToken);
                return item is null ? Results.NotFound(new { error = "Item was not found." }) : Results.Ok(item);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });

        var companies = app.MapGroup("/api/v1/companies/{companyId:long}")
            .RequireAuthorization()
            .AddEndpointFilterFactory(RequestShapeValidationEndpointFilter.Create);
        companies.MapGet("/items", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetCompanyItemsAsync(companyId, cancellationToken)));
        companies.MapGet("/items/page", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25,
            long? categoryId = null,
            string? search = null) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            if (categoryId is <= 0)
                return Results.BadRequest(new { error = "Category ID must be positive." });
            if (search?.Length > 120)
                return Results.BadRequest(new { error = "Search must be no more than 120 characters." });
            return Results.Ok(await service.GetCompanyItemsPageAsync(
                companyId, page, pageSize, cancellationToken, categoryId, search));
        });
        companies.MapGet("/items/{itemId:long}", async (
            long companyId,
            long itemId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            var item = await service.GetCompanyItemAsync(companyId, itemId, cancellationToken);
            return item is null ? Results.NotFound(new { error = "Item was not found." }) : Results.Ok(item);
        });
        companies.MapPost("/items", async (
            long companyId,
            CreateItemRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var item = await service.CreateCompanyItemAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/items/{item.Id}", item);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });
        companies.MapPut("/items/{itemId:long}", async (
            long companyId,
            long itemId,
            UpdateItemRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var item = await service.UpdateCompanyItemAsync(companyId, itemId, request, cancellationToken);
                return item is null ? Results.NotFound(new { error = "Item was not found." }) : Results.Ok(item);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });
        companies.MapPost("/items/{itemId:long}/image", async (
            long companyId,
            long itemId,
            IFormFile image,
            IInventoryService service,
            IWebHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            var existingItem = await service.GetCompanyItemAsync(companyId, itemId, cancellationToken);
            if (existingItem is null)
                return Results.NotFound(new { error = "Item was not found." });

            var savedImage = await ImageUpload.SaveAsync(
                image, environment, "items", itemId.ToString(), cancellationToken);
            if (savedImage.Error is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["image"] = [savedImage.Error] });

            ItemDto? updatedItem = null;
            try
            {
                updatedItem = await service.SetCompanyItemImageUrlAsync(
                    companyId, itemId, savedImage.Url, cancellationToken);
            }
            finally
            {
                if (updatedItem?.ImageUrl != savedImage.Url)
                    ImageUpload.Delete(environment, savedImage.Url);
            }

            if (updatedItem is null)
                return Results.NotFound(new { error = "Item was not found." });

            ImageUpload.Delete(environment, existingItem.ImageUrl);
            return Results.Ok(updatedItem);
        })
        .RequireAuthorization()
        .DisableAntiforgery()
        .WithName("UploadItemImage");
        companies.MapGet("/warehouses", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetWarehousesAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/warehouses/page", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetWarehousesPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/warehouses/{warehouseId:long}", async (
            long companyId,
            long warehouseId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var warehouse = await service.GetWarehouseAsync(companyId, warehouseId, cancellationToken);
                return warehouse is null ? Results.NotFound(new { error = "Warehouse was not found in this company." }) : Results.Ok(warehouse);
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/warehouses/{warehouseId:long}/locations", async (
            long companyId,
            long warehouseId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetLocationsAsync(companyId, warehouseId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/warehouses/{warehouseId:long}/locations/{locationId:long}", async (
            long companyId,
            long warehouseId,
            long locationId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            var location = await service.GetLocationAsync(
                companyId, warehouseId, locationId, cancellationToken);
            return location is null
                ? Results.NotFound(new { error = "Warehouse location was not found." })
                : Results.Ok(location);
        });
        companies.MapPost("/warehouses", async (
            long companyId,
            CreateWarehouseRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var warehouse = await service.CreateWarehouseAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/warehouses/{warehouse.Id}", warehouse);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPut("/warehouses/{warehouseId:long}", async (
            long companyId,
            long warehouseId,
            UpdateWarehouseRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var warehouse = await service.UpdateWarehouseAsync(companyId, warehouseId, request, cancellationToken);
                return warehouse is null ? Results.NotFound(new { error = "Warehouse was not found in this company." }) : Results.Ok(warehouse);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPost("/warehouses/{warehouseId:long}/locations", async (
            long companyId,
            long warehouseId,
            CreateWarehouseLocationRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var location = await service.CreateLocationAsync(
                    companyId, warehouseId, request, cancellationToken);
                return Results.Created(
                    $"/api/v1/companies/{companyId}/warehouses/{warehouseId}/locations/{location.Id}",
                    location);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPut("/warehouses/{warehouseId:long}/locations/{locationId:long}", async (
            long companyId,
            long warehouseId,
            long locationId,
            UpdateWarehouseLocationRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var location = await service.UpdateLocationAsync(
                    companyId, warehouseId, locationId, request, cancellationToken);
                return location is null
                    ? Results.NotFound(new { error = "Warehouse location was not found." })
                    : Results.Ok(location);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/balances", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetStockBalancesAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/balances/page", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetStockBalancesPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/movements", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetStockMovementsAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/movements/page", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetStockMovementsPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/counts", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await service.GetCountsAsync(companyId, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/counts/page", async (
            long companyId,
            IInventoryService service,
            CancellationToken cancellationToken,
            int page = 1,
            int pageSize = 25) =>
        {
            if (page < 1 || pageSize is < 1 or > 100)
                return Results.BadRequest(new { error = "Page must be positive and page size must be between 1 and 100." });
            try
            {
                return Results.Ok(await service.GetCountsPageAsync(companyId, page, pageSize, cancellationToken));
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapGet("/inventory/counts/{countId:long}", async (
            long companyId,
            long countId,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var count = await service.GetCountAsync(companyId, countId, cancellationToken);
                return count is null ? Results.NotFound(new { error = "Inventory count was not found in this company." }) : Results.Ok(count);
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPost("/inventory/counts", async (
            long companyId,
            CreateInventoryCountRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var count = await service.CreateCountAsync(companyId, request, cancellationToken);
                return Results.Created($"/api/v1/companies/{companyId}/inventory/counts/{count.Id}", count);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPut("/inventory/counts/{countId:long}", async (
            long companyId,
            long countId,
            UpdateInventoryCountRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var count = await service.UpdateCountAsync(companyId, countId, request, cancellationToken);
                return count is null ? Results.NotFound(new { error = "Inventory count was not found in this company." }) : Results.Ok(count);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPost("/inventory/counts/{countId:long}/post", async (
            long companyId,
            long countId,
            PostInventoryCountRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var count = await service.PostCountAsync(companyId, countId, request, cancellationToken);
                return count is null ? Results.NotFound() : Results.Ok(count);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPost("/inventory/receipts", async (
            long companyId,
            ReceiveStockRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var movement = await service.ReceiveAsync(companyId, request, cancellationToken);
                return Results.Created(
                    $"/api/v1/companies/{companyId}/inventory/movements/{movement.Id}",
                    movement);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });
        companies.MapPost("/inventory/issues", async (
            long companyId,
            IssueStockRequest request,
            IInventoryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var movement = await service.IssueAsync(companyId, request, cancellationToken);
                return Results.Created(
                    $"/api/v1/companies/{companyId}/inventory/movements/{movement.Id}",
                    movement);
            }
            catch (InventoryValidationException exception)
            {
                return ValidationProblem(exception);
            }
            catch (InventoryConflictException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }
            catch (KeyNotFoundException exception)
            {
                return Results.NotFound(new { error = exception.Message });
            }
        });

        return app;
    }

    private static IResult ValidationProblem(InventoryValidationException exception) =>
        Results.ValidationProblem(exception.Errors.ToDictionary(error => error.Key, error => error.Value));
}
