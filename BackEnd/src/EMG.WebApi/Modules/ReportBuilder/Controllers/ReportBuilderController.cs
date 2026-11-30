using System.Security.Claims;
using System.Xml;
using EMG.Api.Modules.ReportBuilder.Dtos;
using EMG.Api.Modules.ReportBuilder.Services;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.ReportBuilder.Controllers;

[ApiController]
[Authorize]
[Route("api/reports/builder")]
public sealed class ReportBuilderController(IReportBuilderService service, ILogger<ReportBuilderController> logger) : ControllerBase
{
    private static readonly string[] SupportedCurrencies = ["EGP", "USD", "EUR"];

    [HttpPost("preview")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<ReportBuilderPreview>> Preview([FromBody] ReportBuilderQuery query, CancellationToken cancellationToken)
    {
        if (!TryNormalizeCurrency(query, out var normalized, out var error)) return BadRequest(error);
        return Ok(await service.PreviewAsync(normalized, CurrentUserId(), HasGlobalProjectAccess(), cancellationToken));
    }

    [HttpPost("export.xlsx")]
    [PermissionAuthorize("reports.export")]
    public async Task<IActionResult> ExportExcel([FromBody] ReportBuilderWorkbookRequest request, CancellationToken cancellationToken)
    {
        if (!TryNormalizeCurrency(request.Query, out var normalizedQuery, out var currencyError)) return BadRequest(currencyError);
        if (!ReportBuilderXlsxWriter.Supports(request.Presentation))
            return BadRequest(new { code = "XLSX_EXPORT_INVALID_PRESENTATION", message = "عرض Excel المحدد غير مدعوم." });

        try
        {
            var preview = await service.PreviewAsync(normalizedQuery, CurrentUserId(), HasGlobalProjectAccess(), cancellationToken,
                includeProjectAmounts: request.Presentation != "custom");
            var workbook = ReportBuilderXlsxWriter.Build(preview, request.Presentation, cancellationToken);
            return File(workbook, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "emg-financial-report.xlsx");
        }
        catch (ReportWorkbookException exception)
        {
            return UnprocessableEntity(new { code = exception.Code, message = exception.Message, section = exception.Section,
                actual = exception.Actual, capacity = exception.Capacity });
        }
        catch (XmlException)
        {
            return UnprocessableEntity(new { code = "XLSX_EXPORT_UNSUPPORTED_VALUE", message = "إحدى قيم التقرير تحتوي على أحرف غير صالحة في Excel." });
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            logger.LogError(exception, "Report Builder could not read or write the XLSX package.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "XLSX_EXPORT_UNAVAILABLE", message = "تعذّر إنشاء ملف Excel. تواصل مع مسؤول النظام." });
        }
    }

    private bool HasGlobalProjectAccess() => User.IsInRole("admin") || User.IsInRole("director") || User.IsInRole("accountant");
    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static bool TryNormalizeCurrency(ReportBuilderQuery query, out ReportBuilderQuery normalized, out object error)
    {
        var currency = string.IsNullOrWhiteSpace(query.Currency) ? "EGP" : query.Currency.Trim().ToUpperInvariant();
        if (!SupportedCurrencies.Contains(currency, StringComparer.Ordinal))
        {
            normalized = query;
            error = new { code = "REPORT_CURRENCY_UNSUPPORTED", message = "العملة غير مدعومة. استخدم EGP أو USD أو EUR." };
            return false;
        }
        normalized = query with { Currency = currency };
        error = new { };
        return true;
    }
}
