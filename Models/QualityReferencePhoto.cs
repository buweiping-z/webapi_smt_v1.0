using System.ComponentModel.DataAnnotations.Schema;

namespace webapi.Models
{
    [Table("quality_reference_photos")]
    public class QualityReferencePhoto
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("check_item_id")]
        public int CheckItemId { get; set; }

        [Column("photo_path")]
        public string PhotoPath { get; set; } = string.Empty;

        [Column("thumbnail_path")]
        public string? ThumbnailPath { get; set; }

        [Column("photo_order")]
        public int PhotoOrder { get; set; } = 0;

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
