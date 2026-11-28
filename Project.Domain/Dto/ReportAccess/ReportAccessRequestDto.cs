using System;

namespace Project.Domain.Dto.ReportAccess
{
    public class CreateReportAccessRequestDto
    {
        public long AchievementDetailsId { get; set; }
        public long? GalleryItemsId { get; set; }
        public string? ReportTitle { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PhoneNumber { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
    }

    public class UpdateReportAccessStatusDto
    {
        public long RequestId { get; set; }
        public string? AccessStatus { get; set; }
        public bool IsApproved { get; set; }
        public string? ReportPageUrl { get; set; }
    }

    public class ReportAccessRequestDto
    {
        public long RequestId { get; set; }
        public long AchievementDetailsId { get; set; }
        public long? GalleryItemsId { get; set; }
        public string? ReportTitle { get; set; }
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Purpose { get; set; }
        public string? AccessStatus { get; set; }
        public bool IsApproved { get; set; }
        public DateTime? ApprovedDate { get; set; }
        public DateTime CreatedDate { get; set; }
        public bool IsActive { get; set; }
    }
}
