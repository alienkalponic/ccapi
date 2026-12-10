using Azure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Project.Application.Common.Repository;
using Project.Domain.Dto.CourseManagement;
using Project.Domain.Model;
using Project.Domain.Utility;
using Project.Infastructure.Data;
using Project.Infastructure.Service;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace Project.Api.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class CourseManagementController : ControllerBase
    {
        private readonly IUnitOfWork _unitofWork;
        private readonly LogService _logService;
        private readonly IApiResponseService _responseService;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly ApplicationDbContext _db;
        private readonly EmailService _emailService;

        public CourseManagementController(
            IUnitOfWork unitofWork,
            LogService logService,
            IConfiguration configuration,
            IApiResponseService responseService,
            IWebHostEnvironment webHostEnvironment,
            ApplicationDbContext db,
            EmailService emailService
        )
        {
            _unitofWork = unitofWork;
            _logService = logService;
            _responseService = responseService;
            _webHostEnvironment = webHostEnvironment;
            _db = db;
            _emailService = emailService;
        }

        #region :: Helper Execution Method ::

        private async Task<ActionResult<ApiResponse>> ExecuteSpAsync(int operationId, object? jsonObject = null, List<SqlParameter>? extraParams = null)
        {
            try
            {
                var parameters = new List<SqlParameter>
                {
                    new SqlParameter("@OPERATION_ID", operationId) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input }
                };

                if (jsonObject != null)
                {
                    parameters.Add(new SqlParameter("@JSON", JsonConvert.SerializeObject(jsonObject)) { SqlDbType = SqlDbType.NVarChar, Direction = ParameterDirection.Input });
                }

                if (extraParams != null && extraParams.Count > 0)
                {
                    parameters.AddRange(extraParams);
                }

                string responseDetails = await _unitofWork.courseManagementRepository.CallStoreProcedure("Sp_Circle_CourseManagement", parameters.ToArray());

                if (string.IsNullOrWhiteSpace(responseDetails))
                {
                    return _responseService.NotFound("No data returned from database.");
                }

                JObject jsonObj = JObject.Parse(responseDetails);

                if (jsonObj.ContainsKey("Status") && Convert.ToBoolean(jsonObj["Status"]))
                {
                    if (jsonObj["TotalItems"] != null || jsonObj["totalitems"] != null)
                    {
                        JToken responseData = jsonObj["Response"];
                        int totalItems = (int?)(jsonObj["TotalItems"] ?? jsonObj["totalitems"]) ?? 0;
                        int itemsPerPage = (int?)(jsonObj["ItemsPerPage"] ?? jsonObj["itemsperpage"]) ?? 10;
                        int currentPage = (int?)(jsonObj["CurrentPage"] ?? jsonObj["currentpage"]) ?? 1;
                        int totalPageCount = (int?)(jsonObj["TotalPageCount"] ?? jsonObj["totalpagecount"]) ?? 1;

                        return _responseService.PaginatedSuccess(
                            responseData != null ? JsonConvert.SerializeObject(responseData) : "[]",
                            totalItems,
                            itemsPerPage,
                            currentPage,
                            totalPageCount
                        );
                    }
                    else
                    {
                        if (jsonObj["enrollmentid"] != null)
                        {
                            return _responseService.Success(JsonConvert.SerializeObject(jsonObj));
                        }
                        JToken resToken = jsonObj["Response"];
                        if (resToken != null)
                        {
                            return _responseService.Success(JsonConvert.SerializeObject(resToken));
                        }
                        return _responseService.Success(jsonObj);
                    }
                }
                else
                {
                    string errorMessage = jsonObj["Response"]?.ToString() ?? "An error occurred while processing your request.";
                    return _responseService.Error(errorMessage);
                }
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, $"CourseManagement_Op_{operationId}");
                return _responseService.Error(ex.Message);
            }
        }

        #endregion

        #region :: A. COURSE APIs ::

        /***************************************
         * Title - Create Course
         * Route - POST api/CourseManagement/create-course
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 1)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("create-course", Name = "CreateCourse")]
        public async Task<ActionResult<ApiResponse>> CreateCourse([FromBody] CreateCourseRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            return await ExecuteSpAsync(1, new { Course = dto });
        }

        /***************************************
         * Title - Update Course
         * Route - PUT api/CourseManagement/update-course
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 2)
         ***************************************/
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-course", Name = "UpdateCourse")]
        public async Task<ActionResult<ApiResponse>> UpdateCourse([FromBody] UpdateCourseRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseId", dto.CourseId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(2, new { Course = dto }, extraParams);
        }

        /***************************************
         * Title - Delete / Deactivate Course
         * Route - DELETE api/CourseManagement/delete-course/{courseId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 3)
         ***************************************/
        [HttpDelete]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("delete-course/{courseId:long}", Name = "DeleteCourse")]
        public async Task<ActionResult<ApiResponse>> DeleteCourse(long courseId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseId", courseId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(3, null, extraParams);
        }

        /***************************************
         * Title - Get All Courses
         * Route - GET api/CourseManagement/get-all-course
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 4)
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-course", Name = "GetAllCourse")]
        public async Task<ActionResult<ApiResponse>> GetAllCourse(
            [FromQuery] long PageSize = 10,
            [FromQuery] long PageNumber = 1,
            [FromQuery] string? Search = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@PageSize", PageSize) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@PageNumber", PageNumber) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@Search", (object?)Search ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar }
            };
            return await ExecuteSpAsync(4, null, extraParams);
        }

        /***************************************
         * Title - Get Course By ID
         * Route - GET api/CourseManagement/get-course/{courseId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 5)
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course/{courseId:long}", Name = "GetCourseById")]
        public async Task<ActionResult<ApiResponse>> GetCourseById(long courseId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseId", courseId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(5, null, extraParams);
        }

        #endregion

        #region :: B. COURSE BATCH APIs ::

        /***************************************
         * Title - Create Course Batch
         * Route - POST api/CourseManagement/create-course-batch
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 6)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("create-course-batch", Name = "CreateCourseBatch")]
        public async Task<ActionResult<ApiResponse>> CreateCourseBatch([FromBody] CreateCourseBatchRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            if (dto.AdvanceAmount > dto.TotalCourseFee || dto.CancellationRetentionAmount > dto.TotalCourseFee)
            {
                return _responseService.Error("Advance or Cancellation Retention amount cannot exceed Total Course Fee.");
            }
            return await ExecuteSpAsync(6, new { CourseBatch = dto });
        }

        /***************************************
         * Title - Update Course Batch
         * Route - PUT api/CourseManagement/update-course-batch
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 7)
         ***************************************/
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-course-batch", Name = "UpdateCourseBatch")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseBatch([FromBody] UpdateCourseBatchRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            if (dto.AdvanceAmount > dto.TotalCourseFee || dto.CancellationRetentionAmount > dto.TotalCourseFee)
            {
                return _responseService.Error("Advance or Cancellation Retention amount cannot exceed Total Course Fee.");
            }
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", dto.CourseBatchId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(7, new { CourseBatch = dto }, extraParams);
        }

        /***************************************
         * Title - Delete Course Batch
         * Route - DELETE api/CourseManagement/delete-course-batch/{courseBatchId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 8)
         ***************************************/
        [HttpDelete]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("delete-course-batch/{courseBatchId:long}", Name = "DeleteCourseBatch")]
        public async Task<ActionResult<ApiResponse>> DeleteCourseBatch(long courseBatchId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", courseBatchId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(8, null, extraParams);
        }

        /***************************************
         * Title - Get All Course Batches
         * Route - GET api/CourseManagement/get-all-course-batch
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 9)
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-course-batch", Name = "GetAllCourseBatch")]
        public async Task<ActionResult<ApiResponse>> GetAllCourseBatch(
            [FromQuery] long PageSize = 10,
            [FromQuery] long PageNumber = 1,
            [FromQuery] string? Search = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@PageSize", PageSize) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@PageNumber", PageNumber) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@Search", (object?)Search ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar }
            };
            return await ExecuteSpAsync(9, null, extraParams);
        }

        /***************************************
         * Title - Get Course Batch By ID
         * Route - GET api/CourseManagement/get-course-batch/{courseBatchId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 10)
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-batch/{courseBatchId:long}", Name = "GetCourseBatchById")]
        public async Task<ActionResult<ApiResponse>> GetCourseBatchById(long courseBatchId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", courseBatchId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(10, null, extraParams);
        }

        #endregion

        #region :: C. COURSE ENROLLMENT APIs ::

        /***************************************
         * Title - Create Course Enrollment (Person + Enrollment + Payment)
         * Route - POST api/CourseManagement/create-enrollment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 11)
         ***************************************/
        [AllowAnonymous]
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("create-enrollment", Name = "CreateEnrollment")]
        public async Task<ActionResult<ApiResponse>> CreateEnrollment([FromBody] CreateCourseEnrollmentRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }

            var rawGender = (dto.Person?.Gender ?? dto.Gender ?? "M").Trim().ToUpperInvariant();
            var genderChar = rawGender.StartsWith("F") ? "F" : (rawGender.StartsWith("O") ? "O" : "M");

            decimal? parsedWeight = null;
            var rawWeight = dto.Person?.Weight ?? dto.Weight;
            if (!string.IsNullOrWhiteSpace(rawWeight) && decimal.TryParse(rawWeight.Trim(), out decimal wVal))
            {
                parsedWeight = wVal;
            }

            var personObj = new
            {
                FullName = dto.Person?.FullName ?? dto.FullName,
                PhoneNumber = dto.Person?.PhoneNumber ?? dto.PhoneNumber,
                Email = dto.Person?.Email ?? dto.Email,
                Gender = genderChar,
                DateOfBirth = dto.Person?.DateOfBirth ?? dto.DateOfBirth,
                FatherMotherName = dto.Person?.FatherMotherName ?? dto.FatherMotherName,
                Address = dto.Person?.Address ?? dto.Address,
                Profession = dto.Person?.Profession ?? dto.Profession,
                MotherTongue = dto.Person?.MotherTongue ?? dto.MotherTongue,
                Height = dto.Person?.Height ?? dto.Height,
                Weight = parsedWeight,
                BloodGroup = dto.Person?.BloodGroup ?? dto.BloodGroup,
                FoodHabit = dto.Person?.FoodHabit ?? dto.FoodHabit,
                PhysicalProblem = dto.Person?.PhysicalProblem ?? dto.PhysicalProblem
            };

            var paymentAmt = dto.InitialPaymentAmount ?? 0;
            var enrollStatus = !string.IsNullOrWhiteSpace(dto.Status)
                ? dto.Status
                : (paymentAmt > 0 ? "CONFIRMED" : "REGISTERED");
            if (IsSpecialConsideration(enrollStatus))
            {
                enrollStatus = "SPECIAL_CONSIDERATION";
                paymentAmt = 0m;
            }

            var enrollmentObj = new
            {
                dto.CourseBatchId,
                dto.RegistrationNumber,
                dto.ReferencePerson,
                dto.FormSubmitted,
                Status = enrollStatus,
                dto.Remarks
            };

            var paymentObj = new
            {
                PaymentDate = dto.PaymentDate ?? DateTime.Now,
                Amount = paymentAmt,
                dto.PaymentMode,
                dto.PaymentReceiver,
                dto.TransactionReference,
                dto.Remarks
            };

            var jsonPayload = new
            {
                Person = personObj,
                Enrollment = enrollmentObj,
                Payment = paymentObj
            };

            var spResult = await ExecuteSpAsync(11, jsonPayload);

            // Trigger Confirmation Email from API via EmailService if email is provided
            string? candidateEmail = (dto.Person?.Email ?? dto.Email)?.Trim();
            if (!string.IsNullOrWhiteSpace(candidateEmail))
            {
                try
                {
                    long createdEnrollmentId = 0;
                    if (spResult?.Result is ObjectResult objRes && objRes.Value is ApiResponse apiResp && apiResp.Success && apiResp.Response != null)
                    {
                        var respStr = apiResp.Response.ToString() ?? "";
                        if (respStr.TrimStart().StartsWith("{"))
                        {
                            var jObj = JObject.Parse(respStr);
                            createdEnrollmentId = (long?)(jObj["enrollmentid"] ?? jObj["EnrollmentId"]) ?? 0;
                        }
                    }

                    if (createdEnrollmentId > 0)
                    {
                        string regNumber = !string.IsNullOrWhiteSpace(dto.RegistrationNumber)
                            ? dto.RegistrationNumber
                            : $"REG-#{createdEnrollmentId}";

                        string courseName = "Training Course";
                        int courseYear = DateTime.Now.Year;
                        decimal totalCourseFee = 4000m;
                        DateTime startDate = new DateTime(DateTime.Now.Year, 12, 28);
                        DateTime endDate = new DateTime(DateTime.Now.Year, 12, 31);

                        var batch = await _db.CourseBatch.AsNoTracking().FirstOrDefaultAsync(b => b.CourseBatchId == dto.CourseBatchId);
                        if (batch != null)
                        {
                            courseYear = batch.CourseYear ?? DateTime.Now.Year;
                            totalCourseFee = batch.TotalCourseFee;
                            if (batch.CourseStartDate.HasValue && batch.CourseStartDate.Value.Year == courseYear)
                            {
                                startDate = batch.CourseStartDate.Value;
                            }
                            if (batch.CourseEndDate.HasValue && batch.CourseEndDate.Value.Year >= courseYear)
                            {
                                endDate = batch.CourseEndDate.Value;
                            }

                            var course = await _db.Course.AsNoTracking().FirstOrDefaultAsync(c => c.CourseId == batch.CourseId);
                            if (course != null && !string.IsNullOrWhiteSpace(course.CourseName))
                            {
                                courseName = course.CourseId == 5 ||
                                             course.CourseName.Contains("OFFICIAL", StringComparison.OrdinalIgnoreCase) ||
                                             course.CourseName.Contains("OFFICAL", StringComparison.OrdinalIgnoreCase)
                                    ? "Official"
                                    : course.CourseName;
                            }
                        }

                        // Resolve journey dates from active ActivityDetails form if not explicitly passed
                        if (string.IsNullOrWhiteSpace(dto.ReportingDateText) || string.IsNullOrWhiteSpace(dto.ReturnDateText))
                        {
                            try
                            {
                                var formAct = await _db.ActivitieDetails.AsNoTracking()
                                    .Where(a => a.IsActive == true && a.IsDeleted != true && a.StartDate != null)
                                    .OrderByDescending(a => a.ActivitieDetailsId)
                                    .FirstOrDefaultAsync();
                                if (formAct != null)
                                {
                                    if (!string.IsNullOrWhiteSpace(formAct.StartDate) && DateTime.TryParse(formAct.StartDate, out var actStart) && actStart.Year >= 2000)
                                    {
                                        startDate = actStart;
                                    }
                                    if (!string.IsNullOrWhiteSpace(formAct.EndDate) && DateTime.TryParse(formAct.EndDate, out var actEnd) && actEnd.Year >= 2000)
                                    {
                                        endDate = actEnd;
                                    }
                                }
                            }
                            catch { }
                        }

                        string receiverDisplayName = dto.PaymentReceiver ?? "Dipto";
                        if (long.TryParse(dto.PaymentReceiver, out long accId) && accId > 0)
                        {
                            var acc = await _db.CourseAccountant.AsNoTracking().FirstOrDefaultAsync(a => a.CourseAccountantId == accId);
                            if (acc != null && !string.IsNullOrWhiteSpace(acc.Name))
                            {
                                receiverDisplayName = acc.Name;
                            }
                        }

                        string subject = $"[Climbers' Circle] Registration Confirmed ({regNumber}) - {courseName} {courseYear}";
                        if (IsSpecialConsideration(enrollStatus))
                        {
                            totalCourseFee = 0m;
                        }
                        string htmlTemplate = BuildEnrollmentConfirmationEmailTemplate(
                            dto,
                            regNumber,
                            enrollStatus,
                            courseName,
                            courseYear,
                            totalCourseFee,
                            paymentAmt,
                            receiverDisplayName,
                            startDate,
                            endDate);

                        await _emailService.SendEmailAsync(candidateEmail, htmlTemplate, subject);
                    }
                }
                catch (Exception ex)
                {
                    _logService.LogCustom(ex.Message, "CourseManagement_CreateEnrollment_SendEmail");
                }
            }

            return spResult;
        }

        private static bool IsSpecialConsideration(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return false;
            var s = status.Trim();
            return s.Equals("SPECIAL_CONSIDERATION", StringComparison.OrdinalIgnoreCase) ||
                   s.Equals("SPECIAL CONSIDERATION", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetOrdinalDaySuffix(int day)
        {
            if (day % 100 >= 11 && day % 100 <= 13) return $"{day}th";
            return (day % 10) switch
            {
                1 => $"{day}st",
                2 => $"{day}nd",
                3 => $"{day}rd",
                _ => $"{day}th"
            };
        }

        private static string BuildEnrollmentConfirmationEmailTemplate(
            CreateCourseEnrollmentRequestDto dto,
            string regNumber,
            string enrollStatus,
            string courseName,
            int courseYear,
            decimal totalCourseFee,
            decimal paid,
            string receiverDisplayName,
            DateTime startDate,
            DateTime endDate)
        {
            string fullName = dto.Person?.FullName ?? dto.FullName ?? "Participant";
            string parentName = dto.Person?.FatherMotherName ?? dto.FatherMotherName ?? "N/A";
            string phone = dto.Person?.PhoneNumber ?? dto.PhoneNumber ?? "N/A";
            string email = dto.Person?.Email ?? dto.Email ?? "N/A";
            string gender = dto.Person?.Gender ?? dto.Gender ?? "N/A";
            DateTime? dob = dto.Person?.DateOfBirth ?? dto.DateOfBirth;
            string dobDisplay = dob.HasValue ? dob.Value.ToString("dd MMM yyyy") : "N/A";
            string bloodGroup = dto.Person?.BloodGroup ?? dto.BloodGroup ?? "N/A";
            string foodHabit = dto.Person?.FoodHabit ?? dto.FoodHabit ?? "VEG";
            string height = dto.Person?.Height ?? dto.Height ?? "";
            string weight = dto.Person?.Weight ?? dto.Weight ?? "";
            string heightDisplay = !string.IsNullOrWhiteSpace(height) ? $"{height} cm" : "N/A";
            string weightDisplay = !string.IsNullOrWhiteSpace(weight) ? $"{weight} Kg" : "N/A";
            string address = dto.Person?.Address ?? dto.Address ?? "N/A";
            string remarks = dto.Remarks ?? "";

            bool isOfficial = courseName.Equals("Official", StringComparison.OrdinalIgnoreCase) ||
                              courseName.Contains("OFFICIAL", StringComparison.OrdinalIgnoreCase) ||
                              courseName.Contains("OFFICAL", StringComparison.OrdinalIgnoreCase);
            string displayCourseName = isOfficial ? "Official" : courseName;
            string roleOrCourseLabel = isOfficial ? "Role / Category" : "Course Applied For";
            string participantLabel = isOfficial ? "Official Name" : "Participant Name";
            string introParagraph = isOfficial
                ? $"Congratulations! Your registration as an <strong>Official ({courseYear})</strong> at <strong>Climbers' Circle</strong> has been confirmed. Please find your official enrollment &amp; payment receipt below."
                : $"Congratulations! Your application for the <strong>{WebUtility.HtmlEncode(displayCourseName)} ({courseYear})</strong> training course at <strong>Climbers' Circle</strong> has been successfully received and enrolled. Please find your official enrollment &amp; payment receipt below.";

            bool isSpecial = IsSpecialConsideration(enrollStatus);
            bool isCancelled = string.Equals(enrollStatus?.Trim(), "CANCELLED", StringComparison.OrdinalIgnoreCase);
            if (isSpecial) totalCourseFee = 0m;
            decimal due = (isSpecial || isCancelled) ? 0m : Math.Max(0m, totalCourseFee - paid);
            string displayEnrollStatus = isSpecial ? "SPECIAL CONSIDERATION (FREE)" : enrollStatus;
            string statusColor = isSpecial
                ? "#7c3aed"
                : (enrollStatus.Equals("CONFIRMED", StringComparison.OrdinalIgnoreCase) ? "#16a34a" : "#d97706");
            string payDateDisplay = (dto.PaymentDate ?? DateTime.Now).ToString("dd MMM yyyy");
            string paymentMode = !string.IsNullOrWhiteSpace(dto.PaymentMode) ? dto.PaymentMode : "UPI";
            string txnRef = !string.IsNullOrWhiteSpace(dto.TransactionReference) ? dto.TransactionReference : "N/A";

            DateTime reportingDate = startDate.Year >= 2000 ? startDate.AddDays(-1) : new DateTime(courseYear, 12, 27);
            DateTime returnDate = endDate.Year >= 2000 ? endDate.AddDays(1) : new DateTime(courseYear + 1, 1, 1);
            string reportingText = !string.IsNullOrWhiteSpace(dto.ReportingDateText)
                ? dto.ReportingDateText.Trim()
                : $"{GetOrdinalDaySuffix(reportingDate.Day)} {reportingDate:MMMM yyyy}";
            string returnText = !string.IsNullOrWhiteSpace(dto.ReturnDateText)
                ? dto.ReturnDateText.Trim()
                : $"{GetOrdinalDaySuffix(returnDate.Day)} {returnDate:MMMM yyyy}";

            return $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset=""utf-8"" />
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
    <title>Course Registration Confirmation - Climbers' Circle</title>
</head>
<body style=""margin:0; padding:0; background-color:#f1f5f9; font-family:'Segoe UI', Roboto, Arial, sans-serif; color:#1e293b;"">
    <table width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background-color:#f1f5f9; padding:28px 12px;"">
        <tr>
            <td align=""center"">
                <table width=""680"" cellpadding=""0"" cellspacing=""0"" style=""max-width:680px; width:100%; background-color:#ffffff; border-radius:14px; overflow:hidden; box-shadow:0 10px 30px rgba(0,0,0,0.08); border:1px solid #e2e8f0;"">
                    
                    <!-- HEADER -->
                    <tr>
                        <td style=""background:linear-gradient(135deg, #111318 0%, #1f2430 100%); padding:28px 32px; border-bottom:4px solid #b08b45; text-align:center;"">
                            <div style=""display:inline-block; background:rgba(176,139,69,0.18); border:1px solid #b08b45; color:#e2c178; font-size:11px; font-weight:700; letter-spacing:1.5px; text-transform:uppercase; padding:5px 14px; border-radius:20px; margin-bottom:10px;"">
                                Official Course Registration Confirmation
                            </div>
                            <h1 style=""margin:0; color:#ffffff; font-size:26px; font-weight:800; letter-spacing:0.8px; text-transform:uppercase;"">
                                CLIMBERS' CIRCLE
                            </h1>
                            <p style=""margin:6px 0 0 0; color:#cbd5e1; font-size:13px;"">
                                1923 Chattra Samity, Raja Subodh Mullick Square, Kolkata - 700013
                            </p>
                            <p style=""margin:4px 0 0 0; color:#b08b45; font-size:12.5px; font-weight:600;"">
                                climberscircle@gmail.com &nbsp;|&nbsp; www.climberscircle.com
                            </p>
                        </td>
                    </tr>

                    <!-- GREETING & STATUS BAR -->
                    <tr>
                        <td style=""padding:28px 32px 16px 32px;"">
                            <table width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background-color:#f8fafc; border:1px solid #e2e8f0; border-left:5px solid {statusColor}; border-radius:8px; padding:16px 20px; margin-bottom:20px;"">
                                <tr>
                                    <td>
                                        <div style=""font-size:12px; color:#64748b; text-transform:uppercase; font-weight:700; letter-spacing:0.5px;"">Registration Number</div>
                                        <div style=""font-size:20px; font-weight:800; color:#0f172a; margin-top:2px;"">{WebUtility.HtmlEncode(regNumber)}</div>
                                    </td>
                                    <td align=""right"">
                                        <span style=""display:inline-block; background-color:{statusColor}; color:#ffffff; font-size:12px; font-weight:700; padding:6px 14px; border-radius:20px; letter-spacing:0.6px; text-transform:uppercase;"">
                                            {WebUtility.HtmlEncode(displayEnrollStatus)}
                                        </span>
                                        <div style=""font-size:12px; color:#64748b; margin-top:6px;"">Date: {DateTime.Now:dd MMM yyyy}</div>
                                    </td>
                                </tr>
                            </table>

                            <p style=""margin:0 0 10px 0; font-size:15px; color:#1e293b;"">
                                Dear <strong>{WebUtility.HtmlEncode(fullName)}</strong>,
                            </p>
                            <p style=""margin:0; font-size:14px; line-height:1.6; color:#475569;"">
                                {introParagraph}
                            </p>
                        </td>
                    </tr>

                    <!-- COURSE & CANDIDATE DETAILS -->
                    <tr>
                        <td style=""padding:8px 32px 20px 32px;"">
                            <h3 style=""margin:0 0 12px 0; font-size:14px; font-weight:700; color:#a01c2b; text-transform:uppercase; letter-spacing:0.6px; border-bottom:2px solid #f1f5f9; padding-bottom:8px;"">
                                1. {(isOfficial ? "Official &amp; Course Information" : "Candidate &amp; Course Information")}
                            </h3>
                            <table width=""100%"" cellpadding=""7"" cellspacing=""0"" style=""font-size:13.5px; border-collapse:collapse;"">
                                <tr style=""background-color:#f8fafc;"">
                                    <td width=""36%"" style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">{roleOrCourseLabel}</td>
                                    <td style=""color:#0f172a; font-weight:700; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(displayCourseName)} ({courseYear})</td>
                                </tr>
                                <tr>
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">{participantLabel}</td>
                                    <td style=""color:#0f172a; font-weight:700; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(fullName)}</td>
                                </tr>
                                <tr style=""background-color:#f8fafc;"">
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Father's / Mother's Name</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(parentName)}</td>
                                </tr>
                                <tr>
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Contact Number</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(phone)}</td>
                                </tr>
                                <tr style=""background-color:#f8fafc;"">
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Email Address</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(email)}</td>
                                </tr>
                                <tr>
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Gender &amp; Date of Birth</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(gender)} &nbsp;|&nbsp; DOB: {dobDisplay}</td>
                                </tr>
                                <tr style=""background-color:#f8fafc;"">
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Blood Group &amp; Food Habit</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">Blood Group: <strong>{WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(bloodGroup) ? "N/A" : bloodGroup)}</strong> &nbsp;|&nbsp; Food: <strong>{WebUtility.HtmlEncode(foodHabit)}</strong></td>
                                </tr>
                                <tr>
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Height &amp; Weight</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">Height: {WebUtility.HtmlEncode(heightDisplay)} &nbsp;|&nbsp; Weight: {WebUtility.HtmlEncode(weightDisplay)}</td>
                                </tr>
                                <tr style=""background-color:#f8fafc;"">
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Residential Address</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(address)}</td>
                                </tr>
                                {(!string.IsNullOrWhiteSpace(remarks) ? $@"
                                <tr>
                                    <td style=""color:#64748b; font-weight:600; border-bottom:1px solid #f1f5f9;"">Additional Details</td>
                                    <td style=""color:#0f172a; border-bottom:1px solid #f1f5f9;"">{WebUtility.HtmlEncode(remarks)}</td>
                                </tr>" : "")}
                            </table>
                        </td>
                    </tr>

                    <!-- PAYMENT RECEIPT SUMMARY -->
                    <tr>
                        <td style=""padding:0 32px 22px 32px;"">
                            <h3 style=""margin:0 0 12px 0; font-size:14px; font-weight:700; color:#16a34a; text-transform:uppercase; letter-spacing:0.6px; border-bottom:2px solid #f1f5f9; padding-bottom:8px;"">
                                2. Payment Receipt &amp; Fee Summary
                            </h3>
                            <table width=""100%"" cellpadding=""10"" cellspacing=""0"" style=""background-color:#f0fdf4; border:1px solid #bbf7d0; border-radius:10px; font-size:13.5px;"">
                                <tr>
                                    <td width=""33%"" align=""center"" style=""border-right:1px solid #bbf7d0;"">
                                        <div style=""font-size:11.5px; color:#64748b; text-transform:uppercase; font-weight:700;"">Total Course Fee</div>
                                        <div style=""font-size:18px; font-weight:800; color:#0f172a; margin-top:4px;"">{totalCourseFee:N2}</div>
                                    </td>
                                    <td width=""33%"" align=""center"" style=""border-right:1px solid #bbf7d0;"">
                                        <div style=""font-size:11.5px; color:#15803d; text-transform:uppercase; font-weight:700;"">Amount Paid</div>
                                        <div style=""font-size:18px; font-weight:800; color:#16a34a; margin-top:4px;"">{paid:N2}</div>
                                    </td>
                                    <td width=""34%"" align=""center"">
                                        <div style=""font-size:11.5px; color:#b91c1c; text-transform:uppercase; font-weight:700;"">Balance Payable</div>
                                        <div style=""font-size:18px; font-weight:800; color:#dc2626; margin-top:4px;"">{due:N2}</div>
                                    </td>
                                </tr>
                            </table>

                            <table width=""100%"" cellpadding=""6"" cellspacing=""0"" style=""margin-top:10px; font-size:13px; color:#334155;"">
                                <tr>
                                    <td><strong>Payment Mode:</strong> {WebUtility.HtmlEncode(paymentMode)}</td>
                                    <td><strong>Payment Receiver:</strong> {WebUtility.HtmlEncode(receiverDisplayName)}</td>
                                </tr>
                                <tr>
                                    <td><strong>Transaction Ref / UTR:</strong> <span style=""font-family:monospace; font-weight:700; color:#0f172a;"">{WebUtility.HtmlEncode(txnRef)}</span></td>
                                    <td><strong>Payment Date:</strong> {payDateDisplay}</td>
                                </tr>
                            </table>
                            <div style=""margin-top:8px; font-size:12px; color:{(isSpecial ? "#6d28d9" : "#b91c1c")}; font-weight:600;"">
                                {(isSpecial ? "* Approved under Special Consideration: Course Fee Waived (Free)." : "* NB: In case of cancellation, advance payment will not be refunded.")}
                            </div>
                        </td>
                    </tr>

                    <!-- JOINING & REPORTING SCHEDULE -->
                    <tr>
                        <td style=""padding:0 32px 24px 32px;"">
                            <h3 style=""margin:0 0 12px 0; font-size:14px; font-weight:700; color:#b08b45; text-transform:uppercase; letter-spacing:0.6px; border-bottom:2px solid #f1f5f9; padding-bottom:8px;"">
                                3. Joining, Reporting &amp; Discipline Instructions
                            </h3>
                            <div style=""background-color:#fffbeb; border:1px solid #fde68a; border-left:4px solid #d97706; border-radius:8px; padding:14px 16px; font-size:13px; line-height:1.6; color:#334155;"">
                                <p style=""margin:0 0 8px 0;"">
                                    <strong>Reporting Point &amp; Time:</strong> Participants are requested to report to Club Officials in front of the Enquiry Booth at <strong>Howrah Station (New Complex)</strong> on <strong>{WebUtility.HtmlEncode(reportingText)} at 10:00 PM</strong> along with their luggage.
                                </p>
                                <p style=""margin:0 0 8px 0;"">
                                    <strong>Contact Officials:</strong> Tanmay (<strong>9903416262</strong>) &nbsp;/&nbsp; Santosh (<strong>8337018081</strong>) &nbsp;/&nbsp; Prabir (<strong>9831002109</strong>)
                                </p>
                                <p style=""margin:0 0 8px 0;"">
                                    <strong>Expected Return:</strong> At Howrah Station on <strong>{WebUtility.HtmlEncode(returnText)} at approx. 4:30 AM</strong>.
                                </p>
                                <p style=""margin:0; color:#92400e; font-weight:600;"">
                                    <strong>Strict Discipline Policy:</strong> Our training course is a serious outdoor training program. Mobile phones will not be allowed from 5:30 AM till 9:30 PM during the course.
                                </p>
                            </div>
                        </td>
                    </tr>

                    <!-- FOOTER -->
                    <tr>
                        <td style=""background-color:#0f172a; padding:20px 32px; text-align:center; color:#94a3b8; font-size:12px;"">
                            <p style=""margin:0 0 4px 0; color:#e2e8f0; font-weight:600;"">Climbers' Circle &bull; Built on Rock, Proven in the Mountains</p>
                            <p style=""margin:0;"">1923 Chattra Samity, Raja Subodh Mullick Square, Kolkata-700013 &bull; climberscircle@gmail.com &bull; www.climberscircle.com</p>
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
         * Title - Update Course Enrollment, Person & Payment
         * Route - PUT api/CourseManagement/update-enrollment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 12)
         ***************************************/

        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-enrollment", Name = "UpdateEnrollment")]
        public async Task<ActionResult<ApiResponse>> UpdateEnrollment([FromBody] UpdateCourseEnrollmentRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }

            var personObj = dto.Person ?? (object)new
            {
                dto.FullName,
                dto.PhoneNumber,
                dto.Email,
                dto.Gender,
                dto.DateOfBirth,
                dto.FatherMotherName,
                dto.Address,
                dto.Profession,
                dto.MotherTongue,
                dto.Height,
                dto.Weight,
                dto.BloodGroup,
                dto.FoodHabit,
                dto.PhysicalProblem
            };

            var enrollmentObj = new
            {
                dto.CourseBatchId,
                dto.RegistrationNumber,
                dto.ReferencePerson,
                dto.FormSubmitted,
                Status=dto.EnrollmentStatus,
                dto.Remarks
            };

            object? paymentObj = null;
            if (dto.Payment != null && ((dto.Payment.PaymentId.HasValue && dto.Payment.PaymentId.Value > 0) || (dto.Payment.Amount ?? 0) > 0))
            {
                paymentObj = dto.Payment;
            }
            else if (dto.PaymentId.HasValue && dto.PaymentId.Value > 0)
            {
                paymentObj = new
                {
                    PaymentId = dto.PaymentId.Value,
                    dto.PaymentDate,
                    Amount = dto.PaymentAmount,
                    dto.PaymentMode,
                    dto.PaymentReceiver,
                    dto.TransactionReference,
                    Remarks = dto.PaymentRemarks ?? dto.Remarks
                };
            }
            else if ((dto.PaymentAmount ?? 0) > 0)
            {
                paymentObj = new
                {
                    PaymentDate = dto.PaymentDate ?? DateTime.Now,
                    Amount = dto.PaymentAmount.Value,
                    dto.PaymentMode,
                    dto.PaymentReceiver,
                    dto.TransactionReference,
                    Remarks = dto.PaymentRemarks ?? dto.Remarks
                };
            }

            var jsonPayload = paymentObj != null ? (object)new
            {
                Person = personObj,
                Enrollment = enrollmentObj,
                Payment = paymentObj
            } : new
            {
                Person = personObj,
                Enrollment = enrollmentObj
            };

            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", dto.EnrollmentId) { SqlDbType = SqlDbType.BigInt }
            };

            return await ExecuteSpAsync(12, jsonPayload, extraParams);
        }

        /***************************************
         * Title - Cancel Enrollment & Auto Calculate Refund
         * Route - POST api/CourseManagement/cancel-enrollment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 13)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("cancel-enrollment", Name = "CancelEnrollment")]
        public async Task<ActionResult<ApiResponse>> CancelEnrollment([FromBody] CancelEnrollmentRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }

            var jsonPayload = new
            {
                Refund = new
                {
                    dto.RefundMode,
                    dto.Reason,
                    dto.TransactionReference
                }
            };

            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", dto.EnrollmentId) { SqlDbType = SqlDbType.BigInt }
            };

            return await ExecuteSpAsync(13, jsonPayload, extraParams);
        }

        /***************************************
         * Title - Get All Course Enrollments
         * Route - GET api/CourseManagement/get-all-enrollment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 14)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-enrollment", Name = "GetAllEnrollment")]
        public async Task<ActionResult<ApiResponse>> GetAllEnrollment(
            [FromQuery] long PageSize = 10,
            [FromQuery] long PageNumber = 1,
            [FromQuery] string? Search = null,
            [FromQuery] int? CourseYear = null,
            [FromQuery] long? CourseId = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@PageSize", PageSize) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@PageNumber", PageNumber) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@Search", (object?)Search ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar },
                new SqlParameter("@CourseYear", (object?)CourseYear ?? DBNull.Value) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@CourseId", (object?)CourseId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(14, null, extraParams);
        }

        /***************************************
         * Title - Get Course Enrollment By ID (Detailed)
         * Route - GET api/CourseManagement/get-enrollment/{id}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 15)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-enrollment/{id:long}", Name = "GetEnrollmentById")]
        public async Task<ActionResult<ApiResponse>> GetEnrollmentById(long id)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", id) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(15, null, extraParams);
        }

        /***************************************
         * Title - Get Complete Enrollment Details
         * Route - GET api/CourseManagement/get-enrollment-details/{id}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 15)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-enrollment-details/{id:long}", Name = "GetEnrollmentDetails")]
        public async Task<ActionResult<ApiResponse>> GetEnrollmentDetails(long id)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", id) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(15, null, extraParams);
        }

        /***************************************
         * Title - Resend Enrollment Confirmation Email
         * Route - POST api/CourseManagement/resend-enrollment-email/{id}
         ***************************************/
        [AllowAnonymous]
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("resend-enrollment-email/{id:long}", Name = "ResendEnrollmentEmail")]
        public async Task<ActionResult<ApiResponse>> ResendEnrollmentEmail(long id)
        {
            try
            {
                if (id <= 0)
                {
                    return _responseService.Error("Invalid Enrollment ID.");
                }

                var extraParams = new List<SqlParameter>
                {
                    new SqlParameter("@OPERATION_ID", 15) { SqlDbType = SqlDbType.Int, Direction = ParameterDirection.Input },
                    new SqlParameter("@EnrollmentId", id) { SqlDbType = SqlDbType.BigInt, Direction = ParameterDirection.Input }
                };

                string responseDetails = await _unitofWork.courseManagementRepository.CallStoreProcedure("Sp_Circle_CourseManagement", extraParams.ToArray());
                if (string.IsNullOrWhiteSpace(responseDetails))
                {
                    return _responseService.NotFound("Enrollment record not found.");
                }

                JObject spJson = JObject.Parse(responseDetails);
                if (spJson["Status"] == null || !Convert.ToBoolean(spJson["Status"]))
                {
                    return _responseService.NotFound(spJson["Response"]?.ToString() ?? "Enrollment record not found.");
                }

                JToken? dataToken = spJson["Response"];
                if (dataToken == null)
                {
                    return _responseService.NotFound("Enrollment details not found.");
                }

                JObject dataObj = dataToken is JArray arr && arr.Count > 0
                    ? (JObject)arr[0]
                    : (dataToken as JObject ?? JObject.Parse(dataToken.ToString()));

                JToken enrollToken = dataObj["Enrollment"] ?? dataObj["enrollment"] ?? dataObj[" EnrollmentDetails"] ?? dataObj["EnrollmentDetails"] ?? dataObj["enrollmentDetails"] ?? dataObj;
                if (enrollToken is JArray eArr && eArr.Count > 0) enrollToken = eArr[0];
                JToken personToken = dataObj["Person"] ?? dataObj["person"] ?? enrollToken["Person"] ?? enrollToken["person"] ?? dataObj;
                if (personToken is JArray pArr && pArr.Count > 0) personToken = pArr[0];
                JToken batchToken = dataObj["Batch"] ?? dataObj["batch"] ?? dataObj["Course"] ?? dataObj["course"] ?? enrollToken["Batch"] ?? enrollToken["batch"] ?? dataObj;
                if (batchToken is JArray bArr && bArr.Count > 0) batchToken = bArr[0];
                JToken? paymentsToken = dataObj["Payments"] ?? dataObj["payments"] ?? enrollToken["Payments"] ?? enrollToken["payments"];

                static string GetStr(JToken? tok, params string[] keys)
                {
                    if (tok == null) return "";
                    if (tok is JArray arr && arr.Count > 0) tok = arr[0];
                    if (tok is not JObject obj) return "";
                    foreach (var k in keys)
                    {
                        var prop = obj.Properties().FirstOrDefault(p => p.Name.Equals(k, StringComparison.OrdinalIgnoreCase));
                        if (prop != null && prop.Value.Type != JTokenType.Null)
                        {
                            return prop.Value.ToString().Trim();
                        }
                    }
                    return "";
                }

                static decimal GetDec(JToken? tok, params string[] keys)
                {
                    string s = GetStr(tok, keys);
                    return decimal.TryParse(s, out decimal d) ? d : 0m;
                }

                static int GetInt(JToken? tok, params string[] keys)
                {
                    string s = GetStr(tok, keys);
                    return int.TryParse(s, out int i) ? i : 0;
                }

                static DateTime? GetDate(JToken? tok, params string[] keys)
                {
                    string s = GetStr(tok, keys);
                    return DateTime.TryParse(s, out DateTime dt) && dt.Year >= 1900 ? dt : null;
                }

                string candidateEmail = GetStr(personToken, "Email", "email");
                if (string.IsNullOrWhiteSpace(candidateEmail))
                {
                    candidateEmail = GetStr(enrollToken, "Email", "email");
                }

                if (string.IsNullOrWhiteSpace(candidateEmail))
                {
                    return _responseService.Error("No email address is registered for this candidate. Please edit the candidate profile and add an email address first.");
                }

                long courseBatchId = (long)GetDec(enrollToken, "CourseBatchId", "BatchId");
                if (courseBatchId <= 0) courseBatchId = (long)GetDec(batchToken, "CourseBatchId", "BatchId");
                if (courseBatchId <= 0) courseBatchId = (long)GetDec(dataObj, "CourseBatchId", "BatchId");

                var dbEnroll = await _db.CourseEnrollment.AsNoTracking().FirstOrDefaultAsync(e => e.EnrollmentId == id);
                if (dbEnroll != null && courseBatchId <= 0)
                {
                    courseBatchId = dbEnroll.CourseBatchId;
                }

                string regNumber = GetStr(enrollToken, "RegistrationNumber");
                if (string.IsNullOrWhiteSpace(regNumber) && dbEnroll != null && !string.IsNullOrWhiteSpace(dbEnroll.RegistrationNumber))
                {
                    regNumber = dbEnroll.RegistrationNumber;
                }
                if (string.IsNullOrWhiteSpace(regNumber)) regNumber = $"REG-#{id}";

                string enrollStatus = GetStr(enrollToken, "EnrollmentStatus", "Status");
                if (string.IsNullOrWhiteSpace(enrollStatus) && dbEnroll != null && !string.IsNullOrWhiteSpace(dbEnroll.Status))
                {
                    enrollStatus = dbEnroll.Status;
                }
                if (string.IsNullOrWhiteSpace(enrollStatus)) enrollStatus = "CONFIRMED";

                string courseName = GetStr(enrollToken, "CourseName");
                if (string.IsNullOrWhiteSpace(courseName)) courseName = GetStr(batchToken, "CourseName");
                if (string.IsNullOrWhiteSpace(courseName)) courseName = GetStr(dataObj, "CourseName");
                if (string.IsNullOrWhiteSpace(courseName)) courseName = "Training Course";

                int courseYear = GetInt(enrollToken, "CourseYear");
                if (courseYear <= 0) courseYear = GetInt(batchToken, "CourseYear");
                if (courseYear <= 0) courseYear = GetInt(dataObj, "CourseYear");
                if (courseYear <= 0) courseYear = DateTime.Now.Year;

                decimal totalCourseFee = GetDec(enrollToken, "TotalCourseFee", "CourseFee");
                if (totalCourseFee <= 0) totalCourseFee = GetDec(batchToken, "TotalCourseFee", "CourseFee");
                if (totalCourseFee <= 0) totalCourseFee = GetDec(dataObj, "TotalCourseFee", "CourseFee");
                if (totalCourseFee <= 0) totalCourseFee = 4000m;

                DateTime startDate = new DateTime(courseYear, 12, 28);
                DateTime endDate = new DateTime(courseYear, 12, 31);

                if (courseBatchId > 0)
                {
                    var batch = await _db.CourseBatch.AsNoTracking().FirstOrDefaultAsync(b => b.CourseBatchId == courseBatchId);
                    if (batch != null)
                    {
                        if (batch.CourseYear.HasValue && batch.CourseYear.Value > 0) courseYear = batch.CourseYear.Value;
                        if (batch.TotalCourseFee > 0) totalCourseFee = batch.TotalCourseFee;
                        if (batch.CourseStartDate.HasValue && batch.CourseStartDate.Value.Year == courseYear)
                        {
                            startDate = batch.CourseStartDate.Value;
                        }
                        if (batch.CourseEndDate.HasValue && batch.CourseEndDate.Value.Year >= courseYear)
                        {
                            endDate = batch.CourseEndDate.Value;
                        }

                        var course = await _db.Course.AsNoTracking().FirstOrDefaultAsync(c => c.CourseId == batch.CourseId);
                        if (course != null && !string.IsNullOrWhiteSpace(course.CourseName))
                        {
                            courseName = course.CourseId == 5 ||
                                         course.CourseName.Contains("OFFICIAL", StringComparison.OrdinalIgnoreCase) ||
                                         course.CourseName.Contains("OFFICAL", StringComparison.OrdinalIgnoreCase)
                                ? "Official"
                                : course.CourseName;
                        }
                    }
                }

                if (courseName.Contains("OFFICIAL", StringComparison.OrdinalIgnoreCase) ||
                    courseName.Contains("OFFICAL", StringComparison.OrdinalIgnoreCase))
                {
                    courseName = "Official";
                }
                if (IsSpecialConsideration(enrollStatus))
                {
                    totalCourseFee = 0m;
                }

                try
                {
                    var formAct = await _db.ActivitieDetails.AsNoTracking()
                        .Where(a => a.IsActive == true && a.IsDeleted != true && a.StartDate != null)
                        .OrderByDescending(a => a.ActivitieDetailsId)
                        .FirstOrDefaultAsync();
                    if (formAct != null)
                    {
                        if (!string.IsNullOrWhiteSpace(formAct.StartDate) && DateTime.TryParse(formAct.StartDate, out var actStart) && actStart.Year >= 2000)
                        {
                            startDate = actStart;
                        }
                        if (!string.IsNullOrWhiteSpace(formAct.EndDate) && DateTime.TryParse(formAct.EndDate, out var actEnd) && actEnd.Year >= 2000)
                        {
                            endDate = actEnd;
                        }
                    }
                }
                catch { }

                decimal totalPaid = GetDec(enrollToken, "TotalPaid", "PaidAmount", "Paid");
                string paymentMode = "UPI";
                string txnRef = "N/A";
                DateTime payDate = GetDate(enrollToken, "RegistrationDate") ?? DateTime.Now;
                string rawReceiver = "Dipto";

                var payments = await _db.CoursePayment.AsNoTracking()
                    .Where(p => p.EnrollmentId == id && p.Amount > 0)
                    .OrderByDescending(p => p.Amount)
                    .ThenByDescending(p => p.PaymentDate)
                    .ToListAsync();

                if (payments.Count > 0)
                {
                    totalPaid = payments.Sum(p => p.Amount);
                    var primaryPay = payments[0];
                    if (!string.IsNullOrWhiteSpace(primaryPay.PaymentMode)) paymentMode = primaryPay.PaymentMode;
                    if (!string.IsNullOrWhiteSpace(primaryPay.TransactionReference)) txnRef = primaryPay.TransactionReference;
                    payDate = primaryPay.PaymentDate;
                    if (!string.IsNullOrWhiteSpace(primaryPay.PaymentReceiver)) rawReceiver = primaryPay.PaymentReceiver;
                }
                else if (paymentsToken is JArray payArr && payArr.Count > 0)
                {
                    var firstPay = payArr.FirstOrDefault(p => GetDec(p, "Amount") > 0) ?? payArr[0];
                    if (totalPaid <= 0) totalPaid = payArr.Sum(p => GetDec(p, "Amount"));
                    string pm = GetStr(firstPay, "PaymentMode", "Mode");
                    if (!string.IsNullOrWhiteSpace(pm)) paymentMode = pm;
                    string tr = GetStr(firstPay, "TransactionReference", "TxnRef");
                    if (!string.IsNullOrWhiteSpace(tr)) txnRef = tr;
                    payDate = GetDate(firstPay, "PaymentDate") ?? payDate;
                    string pr = GetStr(firstPay, "PaymentReceiver", "Receiver");
                    if (!string.IsNullOrWhiteSpace(pr)) rawReceiver = pr;
                }

                string receiverDisplayName = rawReceiver;
                if (long.TryParse(rawReceiver, out long accId) && accId > 0)
                {
                    var acc = await _db.CourseAccountant.AsNoTracking().FirstOrDefaultAsync(a => a.CourseAccountantId == accId);
                    if (acc != null && !string.IsNullOrWhiteSpace(acc.Name))
                    {
                        receiverDisplayName = acc.Name;
                    }
                }

                string rawGender = GetStr(personToken, "Gender");
                string genderFull = rawGender.ToUpperInvariant() switch
                {
                    "F" or "FEMALE" => "FEMALE",
                    "O" or "OTHER" => "OTHER",
                    _ => "MALE"
                };

                var templateDto = new CreateCourseEnrollmentRequestDto
                {
                    CourseBatchId = courseBatchId,
                    RegistrationNumber = regNumber,
                    ReferencePerson = GetStr(enrollToken, "ReferencePerson"),
                    FormSubmitted = true,
                    Status = enrollStatus,
                    Remarks = GetStr(enrollToken, "Remarks"),
                    FullName = GetStr(personToken, "FullName", "Name", "ParticipantName"),
                    PhoneNumber = GetStr(personToken, "PhoneNumber", "Phone"),
                    Email = candidateEmail,
                    Gender = genderFull,
                    DateOfBirth = GetDate(personToken, "DateOfBirth"),
                    FatherMotherName = GetStr(personToken, "FatherMotherName", "FatherOrMotherName"),
                    Address = GetStr(personToken, "Address"),
                    Profession = GetStr(personToken, "Profession"),
                    MotherTongue = GetStr(personToken, "MotherTongue"),
                    Height = GetStr(personToken, "Height"),
                    Weight = GetStr(personToken, "Weight"),
                    BloodGroup = GetStr(personToken, "BloodGroup"),
                    FoodHabit = GetStr(personToken, "FoodHabit"),
                    PhysicalProblem = GetStr(personToken, "PhysicalProblem"),
                    InitialPaymentAmount = totalPaid,
                    PaymentDate = payDate,
                    PaymentMode = paymentMode,
                    PaymentReceiver = receiverDisplayName,
                    TransactionReference = txnRef
                };

                string subject = $"[Climbers' Circle] Registration Confirmed ({regNumber}) - {courseName} {courseYear}";
                string htmlTemplate = BuildEnrollmentConfirmationEmailTemplate(
                    templateDto,
                    regNumber,
                    enrollStatus,
                    courseName,
                    courseYear,
                    totalCourseFee,
                    totalPaid,
                    receiverDisplayName,
                    startDate,
                    endDate);

                await _emailService.SendEmailAsync(candidateEmail, htmlTemplate, subject);

                return _responseService.Success($"Confirmation email resent successfully to {candidateEmail}.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_ResendEnrollmentEmail");
                return _responseService.Error($"Failed to send email: {ex.Message}");
            }
        }

        #endregion

        #region :: D. PAYMENT APIs ::

        /***************************************
         * Title - Add Course Payment
         * Route - POST api/CourseManagement/add-payment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 16)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("add-payment", Name = "AddPayment")]
        public async Task<ActionResult<ApiResponse>> AddPayment([FromBody] AddCoursePaymentRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            if (dto.Amount <= 0)
            {
                return _responseService.Error("Payment Amount must be greater than zero.");
            }

            var jsonPayload = new
            {
                Payment = new
                {
                    dto.PaymentDate,
                    dto.Amount,
                    dto.PaymentMode,
                    dto.PaymentReceiver,
                    dto.TransactionReference,
                    dto.Remarks
                }
            };

            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", dto.EnrollmentId) { SqlDbType = SqlDbType.BigInt }
            };

            return await ExecuteSpAsync(16, jsonPayload, extraParams);
        }

        /***************************************
         * Title - Update Course Payment
         * Route - PUT api/CourseManagement/update-payment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 31)
         ***************************************/

        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-payment", Name = "UpdatePayment")]
        public async Task<ActionResult<ApiResponse>> UpdatePayment([FromBody] UpdateCoursePaymentRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }

            var jsonPayload = new
            {
                Payment = new
                {
                    dto.PaymentDate,
                    dto.Amount,
                    dto.PaymentMode,
                    dto.PaymentReceiver,
                    dto.TransactionReference,
                    dto.Remarks
                }
            };

            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@PaymentId", dto.PaymentId) { SqlDbType = SqlDbType.BigInt }
            };

            return await ExecuteSpAsync(31, jsonPayload, extraParams);
        }

        /***************************************
         * Title - Get Enrollment Payments
         * Route - GET api/CourseManagement/get-enrollment-payments/{enrollmentId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 17)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-enrollment-payments/{enrollmentId:long}", Name = "GetEnrollmentPayments")]
        public async Task<ActionResult<ApiResponse>> GetEnrollmentPayments(long enrollmentId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", enrollmentId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(17, null, extraParams);
        }

        /***************************************
         * Title - Get All Payments
         * Route - GET api/CourseManagement/get-all-payment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 32)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-payment", Name = "GetAllPayment")]
        public async Task<ActionResult<ApiResponse>> GetAllPayment(
            [FromQuery] long PageSize = 10,
            [FromQuery] long PageNumber = 1,
            [FromQuery] string? Search = null,
            [FromQuery] long? CourseId = null,
            [FromQuery] int? CourseYear = null,
            [FromQuery] string? PaymentMode = null,
            [FromQuery] DateTime? DateFrom = null,
            [FromQuery] DateTime? DateTo = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@PageSize", PageSize) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@PageNumber", PageNumber) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@Search", (object?)Search ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar },
                new SqlParameter("@CourseId", (object?)CourseId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt },
                new SqlParameter("@CourseYear", (object?)CourseYear ?? DBNull.Value) { SqlDbType = SqlDbType.Int },
                new SqlParameter("@PaymentMode", (object?)PaymentMode ?? DBNull.Value) { SqlDbType = SqlDbType.VarChar },
                new SqlParameter("@DateFrom", (object?)DateFrom ?? DBNull.Value) { SqlDbType = SqlDbType.Date },
                new SqlParameter("@DateTo", (object?)DateTo ?? DBNull.Value) { SqlDbType = SqlDbType.Date }
            };
            return await ExecuteSpAsync(32, null, extraParams);
        }

        #endregion

        #region :: E. REFUND APIs ::

        /***************************************
         * Title - Add Course Refund
         * Route - POST api/CourseManagement/add-refund
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 18)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("add-refund", Name = "AddRefund")]
        public async Task<ActionResult<ApiResponse>> AddRefund([FromBody] AddCourseRefundRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }

            var jsonPayload = new
            {
                Refund = new
                {
                    dto.RefundDate,
                    dto.RefundAmount,
                    dto.RefundMode,
                    dto.Reason,
                    dto.TransactionReference
                }
            };

            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", dto.EnrollmentId) { SqlDbType = SqlDbType.BigInt }
            };

            return await ExecuteSpAsync(18, jsonPayload, extraParams);
        }

        /***************************************
         * Title - Get Enrollment Refunds
         * Route - GET api/CourseManagement/get-enrollment-refunds/{enrollmentId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 19)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-enrollment-refunds/{enrollmentId:long}", Name = "GetEnrollmentRefunds")]
        public async Task<ActionResult<ApiResponse>> GetEnrollmentRefunds(long enrollmentId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", enrollmentId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(19, null, extraParams);
        }

        /***************************************
         * Title - Get All Refunds
         * Route - GET api/CourseManagement/get-all-refund
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 19)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-refund", Name = "GetAllRefund")]
        public async Task<ActionResult<ApiResponse>> GetAllRefund([FromQuery] long? EnrollmentId = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@EnrollmentId", (object?)EnrollmentId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(19, null, extraParams);
        }

        #endregion

        #region :: F. COURSE OFFICIAL APIs ::

        /***************************************
         * Title - Add Course Official
         * Route - POST api/CourseManagement/add-course-official
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 20)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("add-course-official", Name = "AddCourseOfficial")]
        public async Task<ActionResult<ApiResponse>> AddCourseOfficial([FromBody] AddCourseOfficialRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            return await ExecuteSpAsync(20, new { CourseOfficial = dto });
        }

        /***************************************
         * Title - Update Course Official
         * Route - PUT api/CourseManagement/update-course-official
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 21)
         ***************************************/

        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-course-official", Name = "UpdateCourseOfficial")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseOfficial([FromBody] UpdateCourseOfficialRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseOfficialId", dto.CourseOfficialId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(21, new { CourseOfficial = dto }, extraParams);
        }

        /***************************************
         * Title - Update Official Payment Status
         * Route - PUT api/CourseManagement/update-course-official-payment-status
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 21)
         ***************************************/

        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-course-official-payment-status", Name = "UpdateCourseOfficialPaymentStatus")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseOfficialPaymentStatus([FromBody] UpdateOfficialPaymentStatusDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseOfficialId", dto.CourseOfficialId) { SqlDbType = SqlDbType.BigInt }
            };
            var jsonPayload = new
            {
                CourseOfficial = new
                {
                    dto.PaymentStatus,
                    dto.Remarks
                }
            };
            return await ExecuteSpAsync(21, jsonPayload, extraParams);
        }

        /***************************************
         * Title - Delete Course Official
         * Route - DELETE api/CourseManagement/delete-course-official/{id}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 22)
         ***************************************/
        [HttpDelete]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("delete-course-official/{id:long}", Name = "DeleteCourseOfficial")]
        public async Task<ActionResult<ApiResponse>> DeleteCourseOfficial(long id)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseOfficialId", id) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(22, null, extraParams);
        }

        /***************************************
         * Title - Get All Course Officials
         * Route - GET api/CourseManagement/get-all-course-official
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 23)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-course-official", Name = "GetAllCourseOfficial")]
        public async Task<ActionResult<ApiResponse>> GetAllCourseOfficial([FromQuery] long? CourseBatchId = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", (object?)CourseBatchId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(23, null, extraParams);
        }

        /***************************************
         * Title - Get Course Official By ID
         * Route - GET api/CourseManagement/get-course-official/{id}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 23)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-official/{id:long}", Name = "GetCourseOfficialById")]
        public async Task<ActionResult<ApiResponse>> GetCourseOfficialById(long id)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseOfficialId", id) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(33, null, extraParams);
        }

        #endregion

        #region :: G. COURSE EXPENSE APIs ::

        /***************************************
         * Title - Add Course Expense
         * Route - POST api/CourseManagement/add-course-expense
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 24)
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("add-course-expense", Name = "AddCourseExpense")]
        public async Task<ActionResult<ApiResponse>> AddCourseExpense([FromBody] AddCourseExpenseRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            return await ExecuteSpAsync(24, new { CourseExpense = dto });
        }

        /***************************************
         * Title - Update Course Expense
         * Route - PUT api/CourseManagement/update-course-expense
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 25)
         ***************************************/

        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("update-course-expense", Name = "UpdateCourseExpense")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseExpense([FromBody] UpdateCourseExpenseRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return _responseService.Error("Invalid request model.");
            }
            long resolvedExpenseId = dto.ExpenseId > 0 ? dto.ExpenseId : (dto.CourseExpenseId ?? 0);
            if (resolvedExpenseId <= 0)
            {
                return _responseService.Error("ExpenseId is required.");
            }
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@ExpenseId", resolvedExpenseId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(25, new { CourseExpense = dto }, extraParams);
        }

        /***************************************
         * Title - Delete Course Expense
         * Route - DELETE api/CourseManagement/delete-course-expense/{expenseId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 26)
         ***************************************/
        [HttpDelete]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [HttpPost]
        [Route("delete-course-expense/{expenseId:long}", Name = "DeleteCourseExpense")]
        public async Task<ActionResult<ApiResponse>> DeleteCourseExpense(long expenseId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@ExpenseId", expenseId) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(26, null, extraParams);
        }

        /***************************************
         * Title - Get All Course Expenses
         * Route - GET api/CourseManagement/get-all-course-expense
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 27)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-course-expense", Name = "GetAllCourseExpense")]
        public async Task<ActionResult<ApiResponse>> GetAllCourseExpense([FromQuery] long? CourseBatchId = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", (object?)CourseBatchId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(27, null, extraParams);
        }

        /***************************************
         * Title - Get Course Expense By ID
         * Route - GET api/CourseManagement/get-course-expense/{expenseId}
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 27)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-expense/{expenseId:long}", Name = "GetCourseExpenseById")]
        public async Task<ActionResult<ApiResponse>> GetCourseExpenseById(long expenseId)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            var result = await ExecuteSpAsync(27, null, extraParams);
            if (result.Result is ObjectResult obj && obj.Value is ApiResponse apiResp && apiResp.Response != null)
            {
                var listToken = JToken.Parse(apiResp.Response.ToString() ?? "[]");
                if (listToken is JArray arr)
                {
                    var matched = arr.FirstOrDefault(x =>
                        (long?)(x["ExpenseId"] ?? x["CourseExpenseId"]) == expenseId);
                    if (matched != null)
                    {
                        return _responseService.Success(JsonConvert.SerializeObject(matched));
                    }
                    return _responseService.NotFound("Expense not found.");
                }
            }
            return result;
        }

        #endregion

        #region :: H. COURSE DASHBOARD & REPORTS APIs ::

        /***************************************
         * Title - Get Course Dashboard Summary
         * Route - GET api/CourseManagement/get-course-dashboard
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 28)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-dashboard", Name = "GetCourseDashboard")]
        public async Task<ActionResult<ApiResponse>> GetCourseDashboard([FromQuery] long? CourseBatchId = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", (object?)CourseBatchId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(28, null, extraParams);
        }

        /***************************************
         * Title - Get Year-Wise Course Summary
         * Route - GET api/CourseManagement/get-year-wise-course-summary
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 29)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-year-wise-course-summary", Name = "GetYearWiseCourseSummary")]
        public async Task<ActionResult<ApiResponse>> GetYearWiseCourseSummary([FromQuery] int? CourseYear = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseYear", (object?)CourseYear ?? DBNull.Value) { SqlDbType = SqlDbType.Int }
            };
            return await ExecuteSpAsync(29, null, extraParams);
        }

        /***************************************
         * Title - Get Course Summary By Segment / Course Wise Summary
         * Route - GET api/CourseManagement/get-course-summary-by-segment
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 30)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-summary-by-segment", Name = "GetCourseSummaryBySegment")]
        public async Task<ActionResult<ApiResponse>> GetCourseSummaryBySegment([FromQuery] int? CourseYear = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseYear", (object?)CourseYear ?? DBNull.Value) { SqlDbType = SqlDbType.Int }
            };
            return await ExecuteSpAsync(30, null, extraParams);
        }

        /***************************************
         * Title - Get Course Financial Report
         * Route - GET api/CourseManagement/get-course-financial-report
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 28)
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-financial-report", Name = "GetCourseFinancialReport")]
        public async Task<ActionResult<ApiResponse>> GetCourseFinancialReport([FromQuery] long? CourseBatchId = null)
        {
            var extraParams = new List<SqlParameter>
            {
                new SqlParameter("@CourseBatchId", (object?)CourseBatchId ?? DBNull.Value) { SqlDbType = SqlDbType.BigInt }
            };
            return await ExecuteSpAsync(28, null, extraParams);
        }

        #endregion

        #region:: I. COURSE ACCOUNTANT ::
        /***************************************
         * Title - Get All Courses Accountant Wise
         * Route - GET api/CourseManagement/get-all-course-accountant-wise
         * Procedure - Sp_Circle_CourseManagement (@OPERATION_ID = 4)
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-course-accountant-wise", Name = "GetAllCourseAccountant")]
        public async Task<ActionResult<ApiResponse>> GetAllCourseAccountant()
        {
            try
            {
                var getAllDiplomaDegree = await _unitofWork.courseAccountantRepository.GetAllAsync(u => u.IsActive == true);

                if (getAllDiplomaDegree != null)
                {

                    return _responseService.Success(getAllDiplomaDegree);
                }
                else
                {
                    return _responseService.NotFound("No Data found");
                }
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, $"CourseManagement_linq_GetAllCourseAccountant");
                return _responseService.Error(ex.Message);
            }
            
        }

        /***************************************
         * Title - Get Course Accountant By Id
         * Route - GET api/CourseManagement/get-course-accountant/{id}
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-accountant/{id:long}", Name = "GetCourseAccountantById")]
        public async Task<ActionResult<ApiResponse>> GetCourseAccountantById(long id)
        {
            try
            {
                var accountant = await _unitofWork.courseAccountantRepository.GetAsync(u => u.CourseAccountantId == id, tracked: false);

                if (accountant != null)
                {
                    return _responseService.Success(accountant);
                }
                else
                {
                    return _responseService.NotFound("Course accountant not found.");
                }
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_GetCourseAccountantById");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Create Course Accountant
         * Route - POST api/CourseManagement/create-course-accountant
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("create-course-accountant", Name = "CreateCourseAccountant")]
        public async Task<ActionResult<ApiResponse>> CreateCourseAccountant([FromBody] CreateCourseAccountantDto dto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return _responseService.Error("Invalid request model.");
                }

                if (string.IsNullOrWhiteSpace(dto.Name))
                {
                    return _responseService.Error("Accountant name is required.");
                }

                var trimmedName = dto.Name.Trim();

                var existingAccountant = await _unitofWork.courseAccountantRepository.GetAsync(
                    u => u.Name != null && u.Name.ToLower() == trimmedName.ToLower(),
                    tracked: false
                );

                if (existingAccountant != null)
                {
                    return _responseService.Error("A course accountant with this name already exists.");
                }

                var courseAccountant = new CourseAccountant
                {
                    Name = trimmedName,
                    IsActive = dto.IsActive,
                    CreatedDate = DateTime.Now
                };

                await _unitofWork.courseAccountantRepository.AddAsync(courseAccountant);

                return _responseService.Success("Course accountant created successfully.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_CreateCourseAccountant");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Update Course Accountant
         * Route - PUT api/CourseManagement/update-course-accountant
         ***************************************/

        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [HttpPost]
        [Route("update-course-accountant", Name = "UpdateCourseAccountant")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseAccountant([FromBody] UpdateCourseAccountantDto dto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return _responseService.Error("Invalid request model.");
                }

                if (string.IsNullOrWhiteSpace(dto.Name))
                {
                    return _responseService.Error("Accountant name is required.");
                }

                var existingAccountant = await _unitofWork.courseAccountantRepository.GetAsync(
                    u => u.CourseAccountantId == dto.CourseAccountantId,
                    tracked: true
                );

                if (existingAccountant == null)
                {
                    return _responseService.NotFound("Course accountant not found.");
                }

                var trimmedName = dto.Name.Trim();

                var duplicate = await _unitofWork.courseAccountantRepository.GetAsync(
                    u => u.CourseAccountantId != dto.CourseAccountantId && u.Name != null && u.Name.ToLower() == trimmedName.ToLower(),
                    tracked: false
                );

                if (duplicate != null)
                {
                    return _responseService.Error("Another course accountant with this name already exists.");
                }

                existingAccountant.Name = trimmedName;
                existingAccountant.IsActive = dto.IsActive;

                await _unitofWork.courseAccountantRepository.UpdateAsync(existingAccountant);

                return _responseService.Success("Course accountant updated successfully.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_UpdateCourseAccountant");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Inactive Course Accountant
         * Route - PUT api/CourseManagement/inactive-course-accountant/{id}
         ***************************************/

        [HttpPost]
        [HttpDelete]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("inactive-course-accountant/{id:long}", Name = "InactiveCourseAccountant")]
        public async Task<ActionResult<ApiResponse>> InactiveCourseAccountant(long id)
        {
            try
            {
                if (id <= 0)
                {
                    return _responseService.Error("Invalid course accountant ID.");
                }

                var existingAccountant = await _unitofWork.courseAccountantRepository.GetAsync(
                    u => u.CourseAccountantId == id,
                    tracked: true
                );

                if (existingAccountant == null)
                {
                    return _responseService.NotFound("Course accountant not found.");
                }

                existingAccountant.IsActive = false;
                await _unitofWork.courseAccountantRepository.UpdateAsync(existingAccountant);

                return _responseService.Success("Course accountant inactivated successfully.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_InactiveCourseAccountant");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Delete Course Accountant
         * Route - DELETE api/CourseManagement/delete-course-accountant/{id}
         ***************************************/
        [HttpDelete]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [HttpPost]
        [Route("delete-course-accountant/{id:long}", Name = "DeleteCourseAccountant")]
        public async Task<ActionResult<ApiResponse>> DeleteCourseAccountant(long id)
        {
            return await InactiveCourseAccountant(id);
        }

        /***************************************
         * Title - Update Course Accountant Status (Active / Inactive)
         * Route - PUT api/CourseManagement/update-course-accountant-status/{id}/{isActive}
         ***************************************/

        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [HttpPost]
        [Route("update-course-accountant-status/{id:long}/{isActive:bool}", Name = "UpdateCourseAccountantStatus")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseAccountantStatus(long id, bool isActive)
        {
            try
            {
                if (id <= 0)
                {
                    return _responseService.Error("Invalid course accountant ID.");
                }

                var existingAccountant = await _unitofWork.courseAccountantRepository.GetAsync(
                    u => u.CourseAccountantId == id,
                    tracked: true
                );

                if (existingAccountant == null)
                {
                    return _responseService.NotFound("Course accountant not found.");
                }

                existingAccountant.IsActive = isActive;
                await _unitofWork.courseAccountantRepository.UpdateAsync(existingAccountant);

                string message = isActive
                    ? "Course accountant activated successfully."
                    : "Course accountant inactivated successfully.";

                return _responseService.Success(message);
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_UpdateCourseAccountantStatus");
                return _responseService.Error(ex.Message);
            }
        }
        #endregion

        #region:: J. COURSE EXPENSE CATEGORY ::
        /***************************************
         * Title - Get All Course Expense Categories
         * Route - GET api/CourseManagement/get-all-course-expense-category
         ***************************************/
        [AllowAnonymous]
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-all-course-expense-category", Name = "GetAllCourseExpenseCategory")]
        [Route("get-all-course-expense-category-wise")]
        public async Task<ActionResult<ApiResponse>> GetAllCourseExpenseCategory([FromQuery] bool? isActive = null)
        {
            try
            {
                var categories = isActive.HasValue
                    ? await _unitofWork.courseExpenseCategoryRepository.GetAllAsync(u => u.IsActive == isActive.Value)
                    : await _unitofWork.courseExpenseCategoryRepository.GetAllAsync(u => u.IsActive == true);

                if (categories != null && categories.Count > 0)
                {
                    return _responseService.Success(categories);
                }
                else
                {
                    return _responseService.NotFound("No Data found");
                }
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_GetAllCourseExpenseCategory");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Get Course Expense Category By Id
         * Route - GET api/CourseManagement/get-course-expense-category/{id}
         ***************************************/
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("get-course-expense-category/{id:long}", Name = "GetCourseExpenseCategoryById")]
        public async Task<ActionResult<ApiResponse>> GetCourseExpenseCategoryById(long id)
        {
            try
            {
                var category = await _unitofWork.courseExpenseCategoryRepository.GetAsync(u => u.CourseExpenseCategoryId == id, tracked: false);

                if (category != null)
                {
                    return _responseService.Success(category);
                }
                else
                {
                    return _responseService.NotFound("Course expense category not found.");
                }
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_GetCourseExpenseCategoryById");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Create Course Expense Category
         * Route - POST api/CourseManagement/create-course-expense-category
         ***************************************/
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Route("create-course-expense-category", Name = "CreateCourseExpenseCategory")]
        public async Task<ActionResult<ApiResponse>> CreateCourseExpenseCategory([FromBody] CreateCourseExpenseCategoryDto dto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return _responseService.Error("Invalid request model.");
                }

                if (string.IsNullOrWhiteSpace(dto.Name))
                {
                    return _responseService.Error("Expense category name is required.");
                }

                var trimmedName = dto.Name.Trim();

                var existingCategory = await _unitofWork.courseExpenseCategoryRepository.GetAsync(
                    u => u.Name != null && u.Name.ToLower() == trimmedName.ToLower(),
                    tracked: false
                );

                if (existingCategory != null)
                {
                    return _responseService.Error("A course expense category with this name already exists.");
                }

                var expenseCategory = new CourseExpenseCategory
                {
                    Name = trimmedName,
                    IsActive = dto.IsActive,
                    CreatedDate = DateTime.Now
                };

                await _unitofWork.courseExpenseCategoryRepository.AddAsync(expenseCategory);

                return _responseService.Success("Course expense category created successfully.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_CreateCourseExpenseCategory");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Update Course Expense Category
         * Route - PUT api/CourseManagement/update-course-expense-category
         ***************************************/
 
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [HttpPost]
        [Route("update-course-expense-category", Name = "UpdateCourseExpenseCategory")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseExpenseCategory([FromBody] UpdateCourseExpenseCategoryDto dto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return _responseService.Error("Invalid request model.");
                }

                if (string.IsNullOrWhiteSpace(dto.Name))
                {
                    return _responseService.Error("Expense category name is required.");
                }

                var existingCategory = await _unitofWork.courseExpenseCategoryRepository.GetAsync(
                    u => u.CourseExpenseCategoryId == dto.CourseExpenseCategoryId,
                    tracked: true
                );

                if (existingCategory == null)
                {
                    return _responseService.NotFound("Course expense category not found.");
                }

                var trimmedName = dto.Name.Trim();

                var duplicate = await _unitofWork.courseExpenseCategoryRepository.GetAsync(
                    u => u.CourseExpenseCategoryId != dto.CourseExpenseCategoryId && u.Name != null && u.Name.ToLower() == trimmedName.ToLower(),
                    tracked: false
                );

                if (duplicate != null)
                {
                    return _responseService.Error("Another course expense category with this name already exists.");
                }

                existingCategory.Name = trimmedName;
                existingCategory.IsActive = dto.IsActive;

                await _unitofWork.courseExpenseCategoryRepository.UpdateAsync(existingCategory);

                return _responseService.Success("Course expense category updated successfully.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_UpdateCourseExpenseCategory");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Inactive Course Expense Category
         * Route - PUT api/CourseManagement/inactive-course-expense-category/{id}
         ***************************************/

        [HttpPost]
        [HttpDelete]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [Route("inactive-course-expense-category/{id:long}", Name = "InactiveCourseExpenseCategory")]
        public async Task<ActionResult<ApiResponse>> InactiveCourseExpenseCategory(long id)
        {
            try
            {
                if (id <= 0)
                {
                    return _responseService.Error("Invalid course expense category ID.");
                }

                var existingCategory = await _unitofWork.courseExpenseCategoryRepository.GetAsync(
                    u => u.CourseExpenseCategoryId == id,
                    tracked: true
                );

                if (existingCategory == null)
                {
                    return _responseService.NotFound("Course expense category not found.");
                }

                existingCategory.IsActive = false;
                await _unitofWork.courseExpenseCategoryRepository.UpdateAsync(existingCategory);

                return _responseService.Success("Course expense category inactivated successfully.");
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_InactiveCourseExpenseCategory");
                return _responseService.Error(ex.Message);
            }
        }

        /***************************************
         * Title - Delete Course Expense Category
         * Route - DELETE api/CourseManagement/delete-course-expense-category/{id}
         ***************************************/
        [HttpDelete]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [HttpPost]
        [Route("delete-course-expense-category/{id:long}", Name = "DeleteCourseExpenseCategory")]
        public async Task<ActionResult<ApiResponse>> DeleteCourseExpenseCategory(long id)
        {
            return await InactiveCourseExpenseCategory(id);
        }

        /***************************************
         * Title - Update Course Expense Category Status (Active / Inactive)
         * Route - PUT api/CourseManagement/update-course-expense-category-status/{id}/{isActive}
         ***************************************/

        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [HttpPost]
        [Route("update-course-expense-category-status/{id:long}/{isActive:bool}", Name = "UpdateCourseExpenseCategoryStatus")]
        public async Task<ActionResult<ApiResponse>> UpdateCourseExpenseCategoryStatus(long id, bool isActive)
        {
            try
            {
                if (id <= 0)
                {
                    return _responseService.Error("Invalid course expense category ID.");
                }

                var existingCategory = await _unitofWork.courseExpenseCategoryRepository.GetAsync(
                    u => u.CourseExpenseCategoryId == id,
                    tracked: true
                );

                if (existingCategory == null)
                {
                    return _responseService.NotFound("Course expense category not found.");
                }

                existingCategory.IsActive = isActive;
                await _unitofWork.courseExpenseCategoryRepository.UpdateAsync(existingCategory);

                string message = isActive
                    ? "Course expense category activated successfully."
                    : "Course expense category inactivated successfully.";

                return _responseService.Success(message);
            }
            catch (Exception ex)
            {
                _logService.LogCustom(ex.Message, "CourseManagement_linq_UpdateCourseExpenseCategoryStatus");
                return _responseService.Error(ex.Message);
            }
        }
        #endregion
    }
}
