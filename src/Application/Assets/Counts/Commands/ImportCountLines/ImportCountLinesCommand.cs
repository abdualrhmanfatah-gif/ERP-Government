using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.ImportCountLines;

/// <summary>What the import changed, and the count's current version.</summary>
public record CountImportResult(
    int ProcessedRows,
    int UpdatedLines,
    int CreatedLines,
    byte[] RowVersion);

/// <summary>
/// FR-089: bounded spreadsheet import. Every row is validated before anything is saved;
/// one bad row fails the whole workbook with <c>rows.{index}.{field}</c> keys.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCountsPrepare)]
public record ImportCountLinesCommand(
    int AssetOperationId,
    Stream Content) : IRequest<Result<CountImportResult>>;

public class ImportCountLinesCommandHandler(
    IApplicationDbContext context,
    ICountLineSpreadsheetParser parser,
    IUser user) : IRequestHandler<ImportCountLinesCommand, Result<CountImportResult>>
{
    /// <summary>Mirrors the Web guard; the command re-checks so no caller can bypass it.</summary>
    public const int MaxRows = 1_000;

    public async Task<Result<CountImportResult>> Handle(
        ImportCountLinesCommand request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return Result<CountImportResult>.Failure(
                ErrorCodes.Assets.CountNotFound, ErrorCategory.NotFound,
                "وثيقة الجرد غير موجودة", nameof(ImportCountLinesCommand.AssetOperationId));

        if (CountGuard.EnsureEditable(loaded) is { } frozen)
            return Result<CountImportResult>.Failure(
                frozen.Code ?? ErrorCodes.Assets.CountAlreadyCompleted,
                frozen.Category ?? ErrorCategory.BusinessRule,
                frozen.Message ?? "لا يمكن تعديل هذا الجرد",
                frozen.Target);

        IReadOnlyList<CountLineImportRow> rows;
        try
        {
            rows = parser.Parse(request.Content);
        }
        catch (FormatException)
        {
            return Result<CountImportResult>.Failure(
                ErrorCodes.Assets.CountImportTemplateInvalid, ErrorCategory.Validation,
                "ملف الاستيراد لا يطابق قالب الجرد المعتمد");
        }

        if (rows.Count == 0)
            return Result<CountImportResult>.Failure(
                ErrorCodes.Assets.CountImportTemplateInvalid, ErrorCategory.Validation,
                "ملف الاستيراد لا يحتوي على صفوف بيانات");

        if (rows.Count > MaxRows)
            return Result<CountImportResult>.Failure(
                ErrorCodes.Assets.CountImportTooManyRows, ErrorCategory.Validation,
                $"عدد الصفوف يتجاوز الحد الأقصى ({MaxRows})");

        var lines = await context.AssetCountLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .ToListAsync(ct);

        var byNumber = lines.ToDictionary(l => l.LineNumber);
        var failures = new List<ValidationFailure>();

        var referencedLocationIds = rows
            .Select(r => r.PhysicalLocationId)
            .OfType<int>()
            .Distinct()
            .ToList();
        var existingLocationIds = await context.Locations
            .Where(l => referencedLocationIds.Contains(l.Id))
            .Select(l => l.Id)
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var nextLineNumber = lines.Count == 0 ? 1 : lines.Max(l => l.LineNumber) + 1;
        var updated = 0;
        var created = 0;

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var key = index + 1;

            if (row.FoundState is null || !Enum.IsDefined(row.FoundState.Value))
            {
                failures.Add(new ValidationFailure(
                    $"rows.{key}.foundState", "حالة الوجود غير صالحة"));
                continue;
            }

            if (row.PhysicalLocationId is int locationId
                && !existingLocationIds.Contains(locationId))
            {
                failures.Add(new ValidationFailure(
                    $"rows.{key}.physicalLocationId", "الموقع الفعلي غير موجود"));
                continue;
            }

            if (row.LineNumber > 0)
            {
                if (!byNumber.TryGetValue(row.LineNumber, out var line))
                {
                    failures.Add(new ValidationFailure(
                        $"rows.{key}.lineNumber", "رقم السطر غير موجود في هذا الجرد"));
                    continue;
                }

                if (row.RowVersion is null || !row.RowVersion.SequenceEqual(line.RowVersion))
                {
                    failures.Add(new ValidationFailure(
                        $"rows.{key}.rowVersion",
                        "تم تعديل السطر من قبل مستخدم آخر؛ أعد تحميل الملف ثم أعد المحاولة"));
                    continue;
                }

                var description = line.AssetId is null
                    ? row.UnregisteredDescription ?? line.UnregisteredDescription
                    : null;

                if (line.AssetId is null && string.IsNullOrWhiteSpace(description))
                {
                    failures.Add(new ValidationFailure(
                        $"rows.{key}.unregisteredDescription",
                        "وصف الموجود غير المسجل مطلوب"));
                    continue;
                }

                if (line.AssetId is null && row.PhysicalLocationId is null)
                {
                    failures.Add(new ValidationFailure(
                        $"rows.{key}.physicalLocationId",
                        "الموقع الفعلي مطلوب للصنف غير المسجل"));
                    continue;
                }

                ApplyObservation(
                    line, description, row, user.Id, now);
                updated++;
                continue;
            }

            // A row without a line number adds an unregistered found item; it never
            // invents a registered asset (FR-087).
            if (string.IsNullOrWhiteSpace(row.UnregisteredDescription))
            {
                failures.Add(new ValidationFailure(
                    $"rows.{key}.unregisteredDescription",
                    "وصف الموجود غير المسجل مطلوب"));
                continue;
            }

            if (row.PhysicalLocationId is null)
            {
                failures.Add(new ValidationFailure(
                    $"rows.{key}.physicalLocationId",
                    "الموقع الفعلي مطلوب للصنف غير المسجل"));
                continue;
            }

            var added = new AssetCountLine
            {
                AssetOperationId = request.AssetOperationId,
                LineNumber = nextLineNumber++,
                AssetId = null,
                UnregisteredDescription = row.UnregisteredDescription,
                ObservedSerialNumber = row.ObservedSerialNumber,
                PhysicalLocationId = row.PhysicalLocationId,
                PhysicalEmployeeId = row.PhysicalEmployeeId,
                PhysicalDepartmentId = row.PhysicalDepartmentId,
                PhysicalCondition = row.PhysicalCondition,
                FoundState = row.FoundState.Value,
                IsMatch = false,
                CountedById = user.Id,
                CountedAt = now,
                DiscrepancyNotes = row.DiscrepancyNotes
            };

            context.AssetCountLines.Add(added);
            created++;
        }

        if (failures.Count > 0)
            throw new ERP_Government.Application.Common.Exceptions.ValidationException(failures);

        await context.SaveChangesAsync(ct);

        var rowVersion = await context.AssetOperations
            .Where(o => o.Id == request.AssetOperationId)
            .Select(o => o.RowVersion)
            .FirstAsync(ct);

        return Result<CountImportResult>.Success(new CountImportResult(
            rows.Count, updated, created, rowVersion));
    }

    private static void ApplyObservation(
        AssetCountLine line,
        string? unregisteredDescription,
        CountLineImportRow row,
        int? countedById,
        DateTimeOffset now)
    {
        line.UnregisteredDescription = unregisteredDescription;
        line.ObservedSerialNumber = row.ObservedSerialNumber;
        line.PhysicalLocationId = row.PhysicalLocationId;
        line.PhysicalEmployeeId = row.PhysicalEmployeeId;
        line.PhysicalDepartmentId = row.PhysicalDepartmentId;
        line.PhysicalCondition = row.PhysicalCondition;
        line.FoundState = row.FoundState!.Value;
        line.IsMatch = CountObservation.Match(
            line.AssetId,
            line.FoundState,
            new CountObservation.SystemSnapshot(
                line.SystemLocationId,
                line.SystemEmployeeId,
                line.SystemDepartmentId,
                line.SystemCondition),
            line.PhysicalLocationId,
            line.PhysicalEmployeeId,
            line.PhysicalDepartmentId,
            line.PhysicalCondition);
        line.CountedById = countedById;
        line.CountedAt = now;
        line.DiscrepancyNotes = row.DiscrepancyNotes;
    }
}
