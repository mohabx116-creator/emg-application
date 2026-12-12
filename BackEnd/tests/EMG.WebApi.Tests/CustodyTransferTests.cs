using System.Security.Claims;
using EMG.Api.Modules.Advances.Controllers;
using EMG.Api.Modules.Workflow.Services;
using EMG.Api.Modules.Notifications.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class CustodyTransferTests
{
    [Fact]
    public void CustodyTransfersAreRetiredUnderRef01()
    {
        // Owner decision 2026-12-12 (REF-01): Engineer financial custody transfers are retired and return 410 Gone.
        var controller = new CustodyTransfersController { ControllerContext = Context(1) };
        Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<ObjectResult>(controller.Custodians(1)).StatusCode);
        Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<ObjectResult>(controller.PayingCustodians(1)).StatusCode);
        Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<ObjectResult>(controller.List(1)).StatusCode);
        Assert.Equal(StatusCodes.Status410Gone, Assert.IsType<ObjectResult>(controller.Create(1, new(null, 2, 10000, "EGP", DateTime.UtcNow.Date, "T-1", null))).StatusCode);
    }

    private static ControllerContext Context(int userId) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "qa"))
        }
    };
}
