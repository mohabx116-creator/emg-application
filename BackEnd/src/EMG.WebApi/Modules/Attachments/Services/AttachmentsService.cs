using EMG.Api.Modules.Attachments.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Data;
using SkiaSharp;

namespace EMG.Api.Modules.Attachments.Services;

public sealed class AttachmentsService(EmgDbContext db, IWebHostEnvironment environment) : IAttachmentsService
{
    private static readonly HashSet<string> AllowedExtensions = [".pdf", ".jpg", ".jpeg", ".png", ".webp", ".xlsx", ".xls", ".docx", ".doc"];
    private static readonly HashSet<string> ExecutionImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    private const long MaxFileSize = 20 * 1024 * 1024;
    private const int MaxImageWidth = 10000;
    private const int MaxImageHeight = 10000;
    private const long MaxDecodedPixels = 40_000_000;
    private const string ViewPermission = "attachments.view";
    private const string UploadPermission = "attachments.upload";

    private enum AttachmentAccess { None, Own, Project }

    public async Task<IReadOnlyList<AttachmentSummary>> GetAsync(string entityType, int entityId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var normalizedType = Normalize(entityType);
        var access = await GetAccessAsync(normalizedType, entityId, userId, isAdmin, cancellationToken, false);
        if (access == AttachmentAccess.None) return [];
        return await db.Set<Attachment>().AsNoTracking()
            .Where(item => item.EntityType == normalizedType && item.EntityId == entityId &&
                (access == AttachmentAccess.Project || item.UploadedByUserId == userId))
            .OrderByDescending(item => item.UploadedAtUtc).Select(ToSummary()).ToListAsync(cancellationToken);
    }

    public async Task<AttachmentSummary?> UploadAsync(string entityType, int entityId, IFormFile file, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var normalizedType = Normalize(entityType);
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (file.Length <= 0 || file.Length > MaxFileSize || !AllowedExtensions.Contains(extension) ||
            (normalizedType == "execution-update" && (!ExecutionImageExtensions.Contains(extension) || !await HasImageSignatureAsync(file, extension, cancellationToken))) ||
            normalizedType == "project-import" ||
            (await GetAccessAsync(normalizedType, entityId, userId, isAdmin, cancellationToken, true)) == AttachmentAccess.None)
            return null;

        var access = await GetAccessAsync(normalizedType, entityId, userId, isAdmin, cancellationToken, true);
        if (access == AttachmentAccess.None) return null;
        await using var tx = normalizedType == "execution-update" ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken) : null;
        if (normalizedType == "execution-update" && db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({(long)entityId});", cancellationToken);
        if (normalizedType == "execution-update" && await db.Attachments.CountAsync(item => item.EntityType == normalizedType && item.EntityId == entityId, cancellationToken) >= 10) return null;
        var uploadsRoot = Path.Combine(environment.ContentRootPath, "uploads", normalizedType, entityId.ToString());
        Directory.CreateDirectory(uploadsRoot);
        var storedName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(uploadsRoot, storedName);
        string contentType;
        long storedSize;
        try
        {
            if (normalizedType == "execution-update")
            {
                (contentType, storedSize) = await NormalizeImageAsync(file, fullPath, extension, cancellationToken);
            }
            else
            {
                await using var stream = File.Create(fullPath);
                await file.CopyToAsync(stream, cancellationToken);
                contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
                storedSize = file.Length;
            }
        }
        catch
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
            throw;
        }
        var attachment = new Attachment
        {
            EntityType = normalizedType, EntityId = entityId, OriginalFileName = Path.GetFileName(file.FileName),
            StoredFileName = storedName, RelativePath = Path.Combine("uploads", normalizedType, entityId.ToString(), storedName),
            ContentType = contentType,
            SizeInBytes = storedSize, UploadedByUserId = userId
        };
        db.Set<Attachment>().Add(attachment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (IsSerializationFailure(exception))
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
            return null;
        }
        catch
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
            throw;
        }
        if (tx is not null) await tx.CommitAsync(cancellationToken);
        return ToSummary(attachment);
    }

    public async Task<AttachmentDownload?> GetDownloadAsync(int id, int? userId, bool isAdmin, CancellationToken cancellationToken, string? expectedEntityType = null, int? expectedEntityId = null)
    {
        var attachment = await db.Set<Attachment>().AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (attachment is null) return null;
        if (expectedEntityType is not null && (attachment.EntityType != Normalize(expectedEntityType) || attachment.EntityId != expectedEntityId)) return null;
        var access = await GetAccessAsync(attachment.EntityType, attachment.EntityId, userId, isAdmin, cancellationToken, false);
        if (access == AttachmentAccess.None || (access == AttachmentAccess.Own && attachment.UploadedByUserId != userId))
            return null;
        var uploadsRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "uploads"));
        var path = Path.GetFullPath(Path.Combine(environment.ContentRootPath, attachment.RelativePath));
        var allowedPath = uploadsRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(allowedPath, StringComparison.OrdinalIgnoreCase) && File.Exists(path)
            ? new AttachmentDownload(path, attachment.OriginalFileName, attachment.ContentType)
            : null;
    }

    private async Task<AttachmentAccess> GetAccessAsync(string entityType, int entityId, int? userId, bool isAdmin,
        CancellationToken cancellationToken, bool upload)
    {
        if (userId is not int accountId) return AttachmentAccess.None;
        var projectId = entityType switch
        {
            "project-import" => (int?)entityId,
            "supplier-supply" => await db.SupplierSupplies.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "supplier-payment" => await db.SupplierPayments.Where(item => item.Id == entityId)
                .Select(item => item.ProjectId ?? (item.Supply != null ? (int?)item.Supply.ProjectId : null))
                .FirstOrDefaultAsync(cancellationToken),
            "supplier-invoice" => await db.SupplierInvoices.Where(item => item.Id == entityId)
                .Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "site-movement" => await db.SiteMovements.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "contractor-payment" => await db.ContractorPayments.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "contractor-statement" => await db.ContractorStatements.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "excavation" => await db.ExcavationRecords.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "concrete" => await db.ConcreteRecords.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "steel" => await db.SteelRecords.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "finishing" => await db.FinishingRecords.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "advance-payment" => await db.AdvancePayments.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            "execution-update" => await db.ProjectExecutionUpdates.Where(item => item.Id == entityId).Select(item => (int?)item.ProjectId).FirstOrDefaultAsync(cancellationToken),
            _ => null
        };
        if (projectId is not int project || !await db.Projects.AnyAsync(item => item.Id == project, cancellationToken))
            return AttachmentAccess.None;
        if (entityType == "execution-update" && await db.ProjectExecutionUpdates.AnyAsync(item => item.Id == entityId && item.IsHidden, cancellationToken))
            return AttachmentAccess.None;
        if (isAdmin) return AttachmentAccess.Project;

        var requiredPermissions = RequiredPermissions(entityType, upload);
        var grants = await db.UserRoles
            .Where(link => link.UserId == accountId && link.User.IsActive)
            .SelectMany(link => link.Role.RolePermissions.Where(grant => requiredPermissions.Contains(grant.Permission.Code))
                .Select(grant => new { Code = grant.Permission.Code, grant.Scope, Role = link.Role.Name }))
            .ToListAsync(cancellationToken);
        var grantsByCode = requiredPermissions.ToDictionary(code => code,
            code => grants.Where(grant => grant.Code == code).ToList(), StringComparer.Ordinal);
        if (grantsByCode.Values.Any(items => items.Count == 0))
            return AttachmentAccess.None;
        var hasGlobalIntersection = grantsByCode.Values.All(items =>
            items.Any(grant => grant.Scope == "all" && (grant.Role == "director" || grant.Role == "accountant")));
        if (hasGlobalIntersection)
            return AttachmentAccess.Project;

        if (!await db.UserProjectAssignments.AnyAsync(item => item.UserId == accountId && item.ProjectId == project && item.IsActive, cancellationToken))
            return AttachmentAccess.None;
        if (grantsByCode.Values.All(items => items.Any(grant => grant.Scope is "all" or "assigned" or "project")))
            return AttachmentAccess.Project;
        var genericPermissionGrants = grantsByCode[upload ? UploadPermission : ViewPermission];
        return genericPermissionGrants.Any(grant => grant.Scope == "own") ? AttachmentAccess.Own : AttachmentAccess.None;
    }

    private static string Normalize(string value) => value.Trim().ToLowerInvariant();
    private static string[] RequiredPermissions(string entityType, bool upload) =>
        [upload ? UploadPermission : ViewPermission, ModulePermission(entityType, upload)];

    private static string ModulePermission(string entityType, bool upload) => entityType switch
    {
        "project-import" => "projects.view",
        "supplier-supply" or "supplier-invoice" => upload ? "suppliers.supplies-create" : "suppliers.view",
        "supplier-payment" or "contractor-payment" => upload ? "suppliers.payments-create" : "suppliers.view",
        "contractor-statement" => upload ? "suppliers.post" : "suppliers.view",
        "site-movement" => upload ? "site-movements.create" : "site-movements.view",
        "excavation" => upload ? "excavation.create" : "excavation.view",
        "concrete" => upload ? "concrete.create" : "concrete.view",
        "steel" => upload ? "steel.create" : "steel.view",
        "finishing" => upload ? "finishing.create" : "finishing.view",
        "advance-payment" => upload ? "advances.create" : "advances.view",
        "execution-update" => upload ? "execution-monitoring.updates-create" : "execution-monitoring.view",
        _ => "projects.view"
    };
    private static async Task<bool> HasImageSignatureAsync(IFormFile file, string extension, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        var header = new byte[12]; var read = await stream.ReadAsync(header.AsMemory(0, header.Length), ct);
        if (extension is ".jpg" or ".jpeg") return read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        if (extension == ".png") return read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        return read >= 12 && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8);
    }
    private static bool IsSerializationFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is Npgsql.PostgresException { SqlState: "40001" }) return true;
        return false;
    }
    private static async Task<(string ContentType, long Size)> NormalizeImageAsync(IFormFile file, string path, string extension, CancellationToken ct)
    {
        await using var source = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        using var codecInput = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(codecInput) ?? throw new InvalidDataException("The uploaded file is not a decodable image.");
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || info.Width > MaxImageWidth || info.Height > MaxImageHeight || (long)info.Width * info.Height > MaxDecodedPixels)
            throw new InvalidDataException("Image dimensions exceed the permitted limit.");
        using var decodeInput = new MemoryStream(bytes, writable: false);
        using var image = SKBitmap.Decode(decodeInput) ?? throw new InvalidDataException("The uploaded file is not a decodable image.");
        using var encoded = image.Encode(extension is ".jpg" or ".jpeg" ? SKEncodedImageFormat.Jpeg : extension == ".png" ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Webp, 90)
            ?? throw new InvalidDataException("The uploaded file could not be normalized.");
        await using (var output = File.Create(path)) encoded.SaveTo(output);
        return (extension is ".jpg" or ".jpeg" ? "image/jpeg" : extension == ".png" ? "image/png" : "image/webp", new FileInfo(path).Length);
    }
    private static System.Linq.Expressions.Expression<Func<Attachment, AttachmentSummary>> ToSummary() => item => new AttachmentSummary(
        item.Id, item.EntityType, item.EntityId, item.OriginalFileName, item.ContentType, item.SizeInBytes, item.UploadedByUserId, item.UploadedAtUtc);
    private static AttachmentSummary ToSummary(Attachment item) => new(item.Id, item.EntityType, item.EntityId, item.OriginalFileName, item.ContentType, item.SizeInBytes, item.UploadedByUserId, item.UploadedAtUtc);
}
