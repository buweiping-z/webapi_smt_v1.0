using System.ComponentModel.DataAnnotations.Schema;

namespace webapi.Models
{
    [Table("quality_check_items")]
    public class QualityCheckItem
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("station_id")]
        public int StationId { get; set; }

        [Column("item_name")]
        public string ItemName { get; set; } = string.Empty;

        [Column("item_category")]
        public string ItemCategory { get; set; } = string.Empty;

        [Column("check_type")]
        public string CheckType { get; set; } = "判定";

        [Column("unit")]
        public string? Unit { get; set; }

        [Column("normal_min")]
        public decimal? NormalMin { get; set; }

        [Column("normal_max")]
        public decimal? NormalMax { get; set; }

        [Column("require_photo")]
        public bool RequirePhoto { get; set; } = false;

        [Column("expected_detections")]
        public string? ExpectedDetections { get; set; }

        [Column("sort_order")]
        public int SortOrder { get; set; }

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public List<QualityReferencePhoto> ReferencePhotos { get; set; } = new();
    }
}
