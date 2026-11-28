using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Project.Application.Common.Repository;
using Project.Domain.Dto.ReportAccess;
using Project.Domain.Utility;
using Project.Infastructure.Data;
using Project.Infastructure.Service;
using System;
using System.Collections.Generic;
using System.Data;
using System.Net;
using System.Threading.Tasks;

namespace Project.Api.Controllers
{
    [Route("api/Home")]
    [ApiController]
    public class HomeController : ControllerBase
    {
        private readonly IUnitOfWork _unitofWork;
        private readonly ApiResponse apiResponse;
        private SqlParameter[] _paramObj;
        private Dictionary<string, object> _dictionaryObj;
        private readonly LogService _logService;
        private readonly IApiResponseService _responseService;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly ApplicationDbContext _db;
        private readonly EmailService _emailService;

        public HomeController(
            IUnitOfWork unitofWork,
            LogService logService,
            IConfiguration configuration,
            IApiResponseService responseService,
            IWebHostEnvironment webHostEnvironment,
            ApplicationDbContext db,
            EmailService emailService)
        {
            _unitofWork = unitofWork;
            this.apiResponse = new();
            this._dictionaryObj = new Dictionary<string, object>();
            _logService = logService;
            _responseService = responseService;
            _webHostEnvironment = webHostEnvironment;
            _db = db;
            _emailService = emailService;
        }

        /***************************************
         * Title - Create Report Access Request
         * Login Location - PUBLIC WEBSITE
         * Procedure - Sp_Circle_ReportAccessRequest
         * EXEC - EXEC [dbo].[Sp_Circle_ReportAccessRequest] @OPERATION_ID=1
         ***************************************/
        [AllowAnonymous]
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("Create-report-access-request", Name = "CreateReportAccessRequest")]
        public async Task<ActionResult<ApiResponse>> CreateReportAccessRequest([FromBody] CreateReportAccessRequestDto dto)
        {
            try
            {
                var requestObj = new[]
                {
                    new
                    {
                        AchievementDetailsId = dto.AchievementDetailsId,
                        GalleryItemsId = dto.GalleryItemsId ?? 0,
                        ReportTitle = dto.ReportTitle ?? "",
                        FullName = dto.FullName,
                        Email = dto.Email,
                        PhoneNumber = dto.PhoneNumber,
                        Purpose = dto.Purpose
                    }
                };

                _paramObj = new SqlParameter[]
                {
                    new SqlParameter("@OPERATION_ID", 1)
                    {
                        SqlDbType = SqlDbType.Int,
                        Direction = ParameterDirection.Input
                    },
                    new SqlParameter("@JSON", JsonConvert.SerializeObject(requestObj))
                    {
                        SqlDbType = SqlDbType.NVarChar,
                        Direction = ParameterDirection.Input
                    }
                };

                string responseDetails = await _unitofWork.achievementDetailsRepository
                    .CallStoreProcedure("Sp_Circle_ReportAccessRequest", _paramObj);

                if (string.IsNullOrWhiteSpace(responseDetails))
                {
                    return _responseService.Error("No response from database.");
                }

                JObject JSONObj = JObject.Parse(responseDetails);

                if (JSONObj.ContainsKey("Status") && Convert.ToBoolean(JSONObj["Status"]))
                {
                    return _responseService.Success(responseDetails);
                }

                return _responseService.Error((string?)JSONObj["Response"] ?? "Failed to submit request.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CreateReportAccessRequest");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Update / Approve / Reject Report Access Request
         * Login Location - ADMIN PANEL
         * Procedure - Sp_Circle_ReportAccessRequest
         * EXEC - EXEC [dbo].[Sp_Circle_ReportAccessRequest] @OPERATION_ID=2
         ***************************************/
        [AllowAnonymous]
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("Update-report-access-status", Name = "UpdateReportAccessStatus")]
        public async Task<ActionResult<ApiResponse>> UpdateReportAccessStatus([FromBody] UpdateReportAccessStatusDto dto)
        {
            try
            {
                var updateObj = new[]
                {
                    new
                    {
                        RequestId = dto.RequestId,
                        AccessStatus = dto.IsApproved ? "APPROVED" : (string.IsNullOrWhiteSpace(dto.AccessStatus) ? "REJECTED" : dto.AccessStatus),
                        IsApproved = dto.IsApproved
                    }
                };

                _paramObj = new SqlParameter[]
                {
                    new SqlParameter("@OPERATION_ID", 2)
                    {
                        SqlDbType = SqlDbType.Int,
                        Direction = ParameterDirection.Input
                    },
                    new SqlParameter("@JSON", JsonConvert.SerializeObject(updateObj))
                    {
                        SqlDbType = SqlDbType.NVarChar,
                        Direction = ParameterDirection.Input
                    }
                };

                string responseDetails = await _unitofWork.achievementDetailsRepository
                    .CallStoreProcedure("Sp_Circle_ReportAccessRequest", _paramObj);

                JObject JSONObj = JObject.Parse(responseDetails);

                if (JSONObj.ContainsKey("Status") && Convert.ToBoolean(JSONObj["Status"]))
                {
                    bool emailSent = false;
                    if (dto.IsApproved)
                    {
                        try
                        {
                            string recipientEmail = ((string?)JSONObj["Email"] ?? "").Trim();
                            string fullName = ((string?)JSONObj["FullName"] ?? "Member").Trim();
                            string phoneNumber = ((string?)JSONObj["PhoneNumber"] ?? "").Trim();
                            string reportTitle = ((string?)JSONObj["ReportTitle"] ?? "Route Report & Technical Dossier").Trim();
                            long achId = (long?)JSONObj["AchievementDetailsId"] ?? 0;
                            long galId = (long?)JSONObj["GalleryItemsId"] ?? achId;

                            string reportUrl = !string.IsNullOrWhiteSpace(dto.ReportPageUrl)
                                ? dto.ReportPageUrl.Trim()
                                : (galId > 0 ? $"https://climberscircle.com/Home/Gallery/{galId}" : "https://climberscircle.com/GalleryContent");

                            if (!string.IsNullOrWhiteSpace(recipientEmail))
                            {
                                string subject = $"[Climbers' Circle] Report Access Approved - {reportTitle}";
                                string htmlBody = BuildReportAccessApprovalEmailTemplate(fullName, recipientEmail, phoneNumber, reportTitle, reportUrl);
                                await _emailService.SendEmailAsync(recipientEmail, htmlBody, subject);
                                emailSent = true;
                            }
                        }
                        catch (Exception mailEx)
                        {
                            _logService.LogCustom(mailEx.Message, "UpdateReportAccessStatus_SendEmail");
                        }
                    }

                    string baseResp = (string?)JSONObj["Response"] ?? "Permission updated successfully.";
                    if (emailSent)
                    {
                        baseResp += " (Email Sent)";
                    }
                    return _responseService.Success(baseResp);
                }

                return _responseService.Error((string?)JSONObj["Response"] ?? "Failed to update permission.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "UpdateReportAccessStatus");
                return _responseService.Error(ex.Message);
            }
        }

        private static string BuildReportAccessApprovalEmailTemplate(
            string fullName,
            string email,
            string phoneNumber,
            string reportTitle,
            string reportUrl)
        {
            string safeName = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(fullName) ? "Member" : fullName);
            string safeEmail = WebUtility.HtmlEncode(email);
            string safePhone = WebUtility.HtmlEncode(phoneNumber);
            string safeReport = WebUtility.HtmlEncode(reportTitle);
            bool hasPublicUrl = !string.IsNullOrWhiteSpace(reportUrl) &&
                                !reportUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                                !reportUrl.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase);
            string safeUrl = WebUtility.HtmlEncode(hasPublicUrl ? reportUrl : "https://climberscircle.com/GalleryContent");

            return $@"
<!DOCTYPE html>
<html lang='en'>
<head>
    <meta charset='utf-8' />
    <meta name='viewport' content='width=device-width, initial-scale=1.0' />
    <title>Climbers' Circle - Report Access Approved</title>
</head>
<body style='margin:0; padding:0; background-color:#f8fafc; font-family:Segoe UI, Roboto, Helvetica, Arial, sans-serif; color:#1e293b;'>
    <table width='100%' cellpadding='0' cellspacing='0' style='background-color:#f8fafc; padding:24px 12px;'>
        <tr>
            <td align='center'>
                <table width='100%' cellpadding='0' cellspacing='0' style='max-width:600px; background-color:#ffffff; border:1px solid #e2e8f0; border-radius:10px; overflow:hidden;'>
                    <tr>
                        <td style='background-color:#1e293b; padding:20px 26px; border-bottom:3px solid #b08b45;'>
                            <div style='font-size:11px; color:#e2c178; font-weight:700; letter-spacing:1.4px; text-transform:uppercase; margin-bottom:4px;'>Climbers' Circle &bull; Official Archive</div>
                            <h2 style='margin:0; color:#ffffff; font-size:20px; font-weight:700;'>Report Access Permission Approved</h2>
                        </td>
                    </tr>
                    <tr>
                        <td style='padding:24px 26px; color:#334155; font-size:15px; line-height:1.65;'>
                            <p style='margin:0 0 14px 0; color:#0f172a;'>Hello <strong>{safeName}</strong>,</p>
                            <p style='margin:0 0 16px 0;'>
                                Your request to access the technical route report and field log for <strong>{safeReport}</strong> has been reviewed and approved by the Climbers' Circle Administrator.
                            </p>

                            <table width='100%' cellpadding='0' cellspacing='0' style='background-color:#f8fafc; border:1px solid #cbd5e1; border-left:4px solid #b08b45; border-radius:6px; margin-bottom:20px;'>
                                <tr>
                                    <td style='padding:14px 18px;'>
                                        <div style='font-size:12px; color:#0f172a; font-weight:700; text-transform:uppercase; letter-spacing:0.5px; margin-bottom:8px;'>How to Read &amp; Study This Report:</div>
                                        <p style='margin:0 0 10px 0; font-size:13.5px; color:#475569;'>
                                            Open the <strong>{safeReport}</strong> report page on the Climbers' Circle website and enter your registered Email ID and Phone Number in the <strong>&ldquo;Already Have Permission? Verify &amp; Read Report&rdquo;</strong> section:
                                        </p>
                                        <div style='font-size:13.5px; color:#0f172a; line-height:1.75; background:#ffffff; padding:10px 14px; border:1px solid #e2e8f0; border-radius:6px;'>
                                            <div><strong>Report Name:</strong> {safeReport}</div>
                                            <div><strong>Registered Email ID:</strong> {safeEmail}</div>
                                            <div><strong>Registered Phone Number:</strong> {safePhone}</div>
                                        </div>
                                    </td>
                                </tr>
                            </table>

                            {(hasPublicUrl ? $@"
                            <div style='margin:20px 0;'>
                                <a href='{safeUrl}' target='_blank' style='display:inline-block; background-color:#b08b45; color:#ffffff; text-decoration:none; font-weight:600; font-size:14px; padding:11px 22px; border-radius:6px;'>
                                    Open Report Page
                                </a>
                            </div>" : "")}

                            <p style='margin:14px 0 0 0; font-size:13px; color:#64748b;'>
                                Note: This permission grants access specifically to the <strong>{safeReport}</strong> report.
                            </p>
                            <p style='margin:16px 0 0 0; font-size:14px; color:#334155;'>
                                Warm regards,<br />
                                <strong>Climbers' Circle Team</strong>
                            </p>
                        </td>
                    </tr>
                    <tr>
                        <td style='background-color:#f1f5f9; padding:14px 26px; border-top:1px solid #e2e8f0; text-align:center; font-size:12px; color:#64748b;'>
                            &copy; {DateTime.Now.Year} Climbers' Circle &bull; Built on Rock, Proven in the Mountains
                        </td>
                    </tr>
                </table>
            </td>
        </tr>
    </table>
</body>
</html>";
        }

        /***************************************
         * Title - Get All Report Access Requests
         * Login Location - ADMIN PANEL
         * Procedure - Sp_Circle_ReportAccessRequest
         * EXEC - EXEC [dbo].[Sp_Circle_ReportAccessRequest] @OPERATION_ID=3
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [Route("Get-all-report-access-requests/{PageSize:long}/{PageNumber:long}", Name = "GetAllReportAccessRequests")]
        public async Task<ActionResult<ApiResponse>> GetAllReportAccessRequests(
            long PageSize,
            long PageNumber,
            [FromQuery] string? Search = null,
            [FromQuery] string? AccessStatus = null)
        {
            try
            {
                _paramObj = new SqlParameter[]
                {
                    new SqlParameter("@OPERATION_ID", 3) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input },
                    new SqlParameter("@PageSize", PageSize) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input },
                    new SqlParameter("@PageNumber", PageNumber) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input },
                    new SqlParameter("@Search", (object?)Search ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar, Direction = ParameterDirection.Input },
                    new SqlParameter("@AccessStatus", (object?)AccessStatus ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar, Direction = ParameterDirection.Input }
                };

                string responseDetails = await _unitofWork.achievementDetailsRepository
                    .CallStoreProcedure("Sp_Circle_ReportAccessRequest", _paramObj);

                JObject JSONObj = JObject.Parse(responseDetails);

                if (JSONObj.ContainsKey("Status") && Convert.ToBoolean(JSONObj["Status"]))
                {
                    JArray? responseArray = JSONObj["Response"] as JArray;
                    if (responseArray != null && responseArray.Count > 0)
                    {
                        return _responseService.PaginatedSuccess(
                            JsonConvert.SerializeObject(responseArray, Formatting.None),
                            (int)(JSONObj["TotalItems"] ?? responseArray.Count),
                            (int)(JSONObj["ItemsPerPage"] ?? (int)PageSize),
                            (int)(JSONObj["CurrentPage"] ?? (int)PageNumber),
                            (int)(JSONObj["TotalPageCount"] ?? 1)
                        );
                    }
                    return _responseService.NotFound("Response array is empty.");
                }
                else
                {
                    return _responseService.NotFound((string?)JSONObj["Response"] ?? "No data found.");
                }
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "GetAllReportAccessRequests");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Check Report Access Status For Specific User & Report
         * Login Location - PUBLIC WEBSITE
         * Procedure - Sp_Circle_ReportAccessRequest
         * EXEC - EXEC [dbo].[Sp_Circle_ReportAccessRequest] @OPERATION_ID=4
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [Route("Check-report-access", Name = "CheckReportAccess")]
        public async Task<ActionResult<ApiResponse>> CheckReportAccess(
            [FromQuery] long? AchievementDetailsId = null,
            [FromQuery] long? GalleryItemsId = null,
            [FromQuery] long? RequestId = null,
            [FromQuery] string? Email = null,
            [FromQuery] string? PhoneNumber = null)
        {
            try
            {
                _paramObj = new SqlParameter[]
                {
                    new SqlParameter("@OPERATION_ID", 4) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input },
                    new SqlParameter("@AchievementDetailsId", (object?)AchievementDetailsId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt, Direction = ParameterDirection.Input },
                    new SqlParameter("@GalleryItemsId", (object?)GalleryItemsId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt, Direction = ParameterDirection.Input },
                    new SqlParameter("@RequestId", (object?)RequestId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt, Direction = ParameterDirection.Input },
                    new SqlParameter("@Email", (object?)Email ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar, Direction = ParameterDirection.Input },
                    new SqlParameter("@PhoneNumber", (object?)PhoneNumber ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar, Direction = ParameterDirection.Input }
                };

                string responseDetails = await _unitofWork.achievementDetailsRepository
                    .CallStoreProcedure("Sp_Circle_ReportAccessRequest", _paramObj);

                JObject JSONObj = JObject.Parse(responseDetails);

                if (JSONObj.ContainsKey("Status") && Convert.ToBoolean(JSONObj["Status"]))
                {
                    var respToken = JSONObj["Response"];
                    string payloadStr = respToken?.Type == JTokenType.String
                        ? (respToken.ToString() ?? "")
                        : JsonConvert.SerializeObject(respToken);

                    return _responseService.Success(payloadStr);
                }

                return _responseService.NotFound((string?)JSONObj["Response"] ?? "No access request found.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CheckReportAccess");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Delete Report Access Request
         * Login Location - ADMIN PANEL
         * Procedure - Sp_Circle_ReportAccessRequest
         * EXEC - EXEC [dbo].[Sp_Circle_ReportAccessRequest] @OPERATION_ID=5
         ***************************************/
        [AllowAnonymous]
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [Route("Delete-report-access-request/{RequestId:long}", Name = "DeleteReportAccessRequest")]
        public async Task<ActionResult<ApiResponse>> DeleteReportAccessRequest(long RequestId)
        {
            try
            {
                _paramObj = new SqlParameter[]
                {
                    new SqlParameter("@OPERATION_ID", 5) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input },
                    new SqlParameter("@RequestId", RequestId) { SqlDbType = SqlDbType.BigInt, Direction = ParameterDirection.Input }
                };

                string responseDetails = await _unitofWork.achievementDetailsRepository
                    .CallStoreProcedure("Sp_Circle_ReportAccessRequest", _paramObj);

                JObject JSONObj = JObject.Parse(responseDetails);

                if (JSONObj.ContainsKey("Status") && Convert.ToBoolean(JSONObj["Status"]))
                {
                    return _responseService.Success((string?)JSONObj["Response"] ?? "Deleted successfully.");
                }

                return _responseService.Error((string?)JSONObj["Response"] ?? "Data not found.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "DeleteReportAccessRequest");
                return _responseService.Error(ex.Message);
            }
        }
    }
}
