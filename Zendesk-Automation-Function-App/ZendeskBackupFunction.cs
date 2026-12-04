using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ZendeskConfigBackup.Services;

namespace ZendeskConfigBackup.Functions;

public sealed class ZendeskBackupFunction
{
    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly IConfiguration _configuration;
    private readonly ILogger<ZendeskBackupFunction> _logger;

    public ZendeskBackupFunction(
        IConfiguration configuration,
        ILogger<ZendeskBackupFunction> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    [Function(nameof(ZendeskBackupFunction))]
    public async Task<IActionResult> Run(
        [HttpTrigger(
            AuthorizationLevel.Function,
            "post",
            Route = "zendesk/config-backup")]
        HttpRequest request)
    {
        CancellationToken cancellationToken =
            request.HttpContext.RequestAborted;

        string? clientSecret = _configuration["ZENDESK_CLIENT_SECRET"];

        if (string.IsNullOrWhiteSpace(clientSecret))
        {
            _logger.LogError(
                "The ZENDESK_CLIENT_SECRET app setting is missing.");

            return new ObjectResult(
                "The Zendesk client secret is not configured.")
            {
                StatusCode = StatusCodes.Status500InternalServerError
            };
        }

        string baseUrl = _configuration["ZENDESK_BASE_URL"]
            ?? "https://esfa1567428279.zendesk.com";

        string clientId = _configuration["ZENDESK_CLIENT_ID"]
            ?? "Zendesk_Workbook_Backup";

        using var httpClient = new HttpClient();

        var zendesk = new ZendeskClient(
            httpClient,
            baseUrl,
            clientId,
            clientSecret);

        await zendesk.AuthenticateAsync(cancellationToken);

        using var excel = new ExcelExportService();

        await AddSheetAsync(zendesk, excel,
            "/api/v2/macros.json?page[size]=100",
            "macros", "Macros", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/views.json?page[size]=100",
            "views", "Views", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/custom_roles.json",
            "custom_roles", "Roles", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/groups.json?page[size]=100",
            "groups", "Groups", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/users.json?role[]=agent&role[]=admin&page[size]=100",
            "users", "Agents", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/ticket_fields.json?page[size]=100",
            "ticket_fields", "Ticket Fields", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/brands.json?page[size]=100",
            "brands", "Brands", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/ticket_forms.json?page[size]=100",
            "ticket_forms", "Ticket Forms", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/user_fields.json?page[size]=100",
            "user_fields", "User Fields", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/organization_fields.json?page[size]=100",
            "organization_fields", "Organisation Fields", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/recipient_addresses.json?page[size]=100",
            "recipient_addresses", "Emails", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/triggers.json?page[size]=100",
            "triggers", "Triggers", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/automations.json?page[size]=100",
            "automations", "Automations", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/slas/policies.json",
            "sla_policies", "SLAs", cancellationToken);

        await AddSheetAsync(zendesk, excel,
            "/api/v2/business_hours/schedules.json",
            "schedules", "Schedules", cancellationToken);

        await using var workbookStream = new MemoryStream();
        excel.Save(workbookStream);

        byte[] workbookBytes = workbookStream.ToArray();

        _logger.LogInformation(
            "Zendesk configuration backup generated ({ByteCount} bytes).",
            workbookBytes.Length);

        return new FileContentResult(workbookBytes, WorkbookContentType)
        {
            FileDownloadName =
                $"Zendesk_Config_Backup_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx"
        };
    }

    private static async Task AddSheetAsync(
        ZendeskClient zendesk,
        ExcelExportService excel,
        string endpoint,
        string collectionName,
        string sheetName,
        CancellationToken cancellationToken)
    {
        var records = await zendesk.GetAllAsync(
            endpoint,
            collectionName,
            cancellationToken);

        excel.AddSheet(sheetName, records);
    }
}