namespace webapi.Data
{
    using Microsoft.EntityFrameworkCore;
    using webapi.Models;

    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
            ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        }

        public DbSet<InspectionRecord> InspectionRecords { get; set; }
        public DbSet<InspectionTemplate> InspectionTemplates { get; set; }
        public DbSet<InspectionResult> InspectionResults { get; set; }
        public DbSet<InspectionSignature> InspectionSignatures { get; set; }
        public DbSet<InspectionUser> InspectionUsers { get; set; }
        public DbSet<QualifiedInspector> QualifiedInspectors { get; set; }
        public DbSet<Device> Devices { get; set; }
        public DbSet<InspectionPhoto> InspectionPhotos { get; set; }
        public DbSet<InspectionPositionPhoto> InspectionPositionPhotos { get; set; }
        public DbSet<ImageAnalysisResult> ImageAnalysisResults { get; set; }

        // 品质巡检新表
        public DbSet<QualityProduct> QualityProducts { get; set; }
        public DbSet<QualityProcessStation> QualityProcessStations { get; set; }
        public DbSet<QualityCheckItem> QualityCheckItems { get; set; }
        public DbSet<QualitySamplingRule> QualitySamplingRules { get; set; }
        public DbSet<QualityBatch> QualityBatches { get; set; }
        public DbSet<QualityTask> QualityTasks { get; set; }
        public DbSet<QualityTaskResult> QualityTaskResults { get; set; }
        public DbSet<QualityTaskPhoto> QualityTaskPhotos { get; set; }
        public DbSet<QualityAnomaly> QualityAnomalies { get; set; }
        public DbSet<QualityDisposal> QualityDisposals { get; set; }
        public DbSet<QualityStationInspector> QualityStationInspectors { get; set; }
        public DbSet<QualityEngineeringType> QualityEngineeringTypes { get; set; }
        public DbSet<QualityReferencePhoto> QualityReferencePhotos { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // 指定表名（兼容已有的表）
            modelBuilder.Entity<InspectionRecord>(entity =>
            {
                entity.ToTable("inspection_records");
                entity.Property(r => r.Frequency)
                    .HasColumnName("frequency")
                    .HasMaxLength(5)
                    .HasDefaultValue("日");
                entity.Property(r => r.PeriodKey)
                    .HasColumnName("period_key")
                    .HasMaxLength(10)
                    .HasDefaultValue("");
                entity.Property(r => r.Status)
                    .HasColumnName("status")
                    .HasMaxLength(20)
                    .HasDefaultValue("submitted");
                entity.HasIndex(r => new { r.DeviceModel, r.Frequency, r.PeriodKey })
                    .IsUnique()
                    .HasDatabaseName("idx_records_period");
                entity.HasIndex(r => new { r.DeviceModel, r.InspectionTime })
                    .HasDatabaseName("idx_records_device_time");
            });

            modelBuilder.Entity<InspectionTemplate>(entity =>
            {
                entity.ToTable("inspection_templates");
                entity.Property(t => t.Frequency)
                    .HasColumnName("frequency")
                    .HasMaxLength(5)
                    .HasDefaultValue("日");
                entity.Property(t => t.IsMandatory)
                    .HasColumnName("is_mandatory")
                    .HasDefaultValue(true);
                entity.HasMany(t => t.PositionPhotos)
                    .WithOne()
                    .HasForeignKey(p => p.TemplateId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<InspectionResult>(entity =>
            {
                entity.ToTable("inspection_results");
                entity.HasOne(r => r.InspectionRecord)
                    .WithMany()
                    .HasForeignKey(r => r.RecordId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(r => new { r.RecordId, r.ItemName })
                    .IsUnique()
                    .HasDatabaseName("uq_results_record_item");
            });

            modelBuilder.Entity<InspectionUser>(entity =>
            {
                entity.ToTable("inspection_users");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Username).HasColumnName("username");
                entity.Property(e => e.Password).HasColumnName("password");
                entity.Property(e => e.Role).HasColumnName("role");
                entity.Property(e => e.FullName).HasColumnName("full_name");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
            });

            modelBuilder.Entity<QualifiedInspector>(entity =>
            {
                entity.ToTable("qualified_inspectors");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.EmployeeId).HasColumnName("employee_id").HasMaxLength(9).IsRequired();
                entity.Property(e => e.LastName).HasColumnName("last_name").HasMaxLength(6).IsRequired();
                entity.HasIndex(e => e.EmployeeId)
                    .IsUnique()
                    .HasDatabaseName("idx_qualified_inspectors_employee_id");
            });

            modelBuilder.Entity<InspectionPhoto>(entity =>
            {
                entity.ToTable("inspection_photos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.RecordId).HasColumnName("record_id").IsRequired();
                entity.Property(e => e.ItemName).HasColumnName("item_name").HasMaxLength(100).IsRequired();
                entity.Property(e => e.PhotoPath).HasColumnName("photo_path").HasMaxLength(500).IsRequired();
                entity.Property(e => e.ThumbnailPath).HasColumnName("thumbnail_path").HasMaxLength(500);
                entity.Property(e => e.PhotoOrder).HasColumnName("photo_order").HasDefaultValue(0);
                entity.Property(e => e.UploadedBy).HasColumnName("uploaded_by").HasMaxLength(50).HasDefaultValue("");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(e => e.RecordId).HasDatabaseName("idx_photos_record");
                entity.HasIndex(e => new { e.RecordId, e.ItemName }).HasDatabaseName("idx_photos_item");
                // FK + Cascade 由 Program.cs 手动 CREATE TABLE 处理（inspection_photos → inspection_records）
            });

            modelBuilder.Entity<Device>(entity =>
            {
                entity.ToTable("devices");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.DeviceName).HasColumnName("device_name").HasMaxLength(100).IsRequired();
                entity.Property(e => e.DeviceModel).HasColumnName("device_model").HasMaxLength(50).IsRequired();
                entity.Property(e => e.DeviceLocation).HasColumnName("device_location").HasMaxLength(200);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(e => e.DeviceModel).IsUnique().HasDatabaseName("idx_devices_device_model");
            });

            modelBuilder.Entity<InspectionSignature>(entity =>
            {
                entity.HasIndex(s => new { s.DeviceModel, s.Year, s.Month })
                    .HasDatabaseName("idx_signatures_device_period");
            });

            modelBuilder.Entity<InspectionPositionPhoto>(entity =>
            {
                entity.ToTable("inspection_position_photos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TemplateId).HasColumnName("template_id").IsRequired();
                entity.Property(e => e.PhotoPath).HasColumnName("photo_path").HasMaxLength(500).IsRequired();
                entity.Property(e => e.ThumbnailPath).HasColumnName("thumbnail_path").HasMaxLength(500);
                entity.Property(e => e.PhotoOrder).HasColumnName("photo_order").HasDefaultValue(0);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(e => e.TemplateId).HasDatabaseName("idx_position_photos_template");
            });

            modelBuilder.Entity<ImageAnalysisResult>(entity =>
            {
                entity.ToTable("image_analysis_results");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.PhotoId).HasColumnName("photo_id").IsRequired();
                entity.Property(e => e.RecordId).HasColumnName("record_id").IsRequired();
                entity.Property(e => e.ItemName).HasColumnName("item_name").HasMaxLength(100).IsRequired();
                entity.Property(e => e.DetectionsJson).HasColumnName("detections_json").HasMaxLength(65535);
                entity.Property(e => e.PassesCheck).HasColumnName("passes_check").HasDefaultValue(false);
                entity.Property(e => e.AnalysisNote).HasColumnName("analysis_note").HasMaxLength(2000);
                entity.Property(e => e.Confidence).HasColumnName("confidence").HasDefaultValue(0m);
                entity.Property(e => e.ModelName).HasColumnName("model_name").HasMaxLength(100).HasDefaultValue("");
                entity.Property(e => e.ModelVersion).HasColumnName("model_version").HasMaxLength(50).HasDefaultValue("");
                entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).HasDefaultValue("completed");
                entity.Property(e => e.ErrorMessage).HasColumnName("error_message").HasMaxLength(1000);
                entity.Property(e => e.AnalyzedAt).HasColumnName("analyzed_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(e => e.PhotoId).HasDatabaseName("idx_analysis_photo");
                entity.HasIndex(e => e.RecordId).HasDatabaseName("idx_analysis_record");
                entity.HasIndex(e => new { e.RecordId, e.ItemName }).HasDatabaseName("idx_analysis_record_item");
                // FK + Cascade 由 Program.cs 手动 CREATE TABLE 处理（image_analysis_results → inspection_photos）
            });

            // 品质巡检表配置
            modelBuilder.Entity<QualityProduct>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ProductCode).HasColumnName("product_code").HasMaxLength(50).IsRequired();
                entity.Property(e => e.ProductName).HasColumnName("product_name").HasMaxLength(100).IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.ProductCode).IsUnique().HasDatabaseName("uq_quality_products_code");
            });

            modelBuilder.Entity<QualityProcessStation>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ProductCode).HasColumnName("product_code").HasMaxLength(50).IsRequired();
                entity.Property(e => e.StationName).HasColumnName("station_name").HasMaxLength(100).IsRequired();
                entity.Property(e => e.StationOrder).HasColumnName("station_order");
                entity.Property(e => e.EngineeringTypeId).HasColumnName("engineering_type_id").HasDefaultValue(0);
                entity.Property(e => e.RequirePhoto).HasColumnName("require_photo").HasDefaultValue(false);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => new { e.ProductCode, e.StationOrder }).HasDatabaseName("idx_quality_stations_product_order");
                entity.HasMany(s => s.CheckItems)
                    .WithOne()
                    .HasForeignKey(ci => ci.StationId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany<QualityStationInspector>()
                    .WithOne()
                    .HasForeignKey(si => si.StationId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<QualityCheckItem>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.StationId).HasColumnName("station_id");
                entity.Property(e => e.ItemName).HasColumnName("item_name").HasMaxLength(100).IsRequired();
                entity.Property(e => e.ItemCategory).HasColumnName("item_category").HasMaxLength(50).IsRequired();
                entity.Property(e => e.CheckType).HasColumnName("check_type").HasMaxLength(20).HasDefaultValue("判定");
                entity.Property(e => e.Unit).HasColumnName("unit").HasMaxLength(20);
                entity.Property(e => e.NormalMin).HasColumnName("normal_min");
                entity.Property(e => e.NormalMax).HasColumnName("normal_max");
                entity.Property(e => e.RequirePhoto).HasColumnName("require_photo").HasDefaultValue(false);
                entity.Property(e => e.ExpectedDetections).HasColumnName("expected_detections").HasMaxLength(100);
                entity.Property(e => e.SortOrder).HasColumnName("sort_order");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.StationId).HasDatabaseName("idx_quality_checkitems_station");
                entity.HasMany(ci => ci.ReferencePhotos)
                    .WithOne()
                    .HasForeignKey(p => p.CheckItemId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<QualitySamplingRule>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ProductCode).HasColumnName("product_code").HasMaxLength(50).IsRequired();
                entity.Property(e => e.TriggerType).HasColumnName("trigger_type").HasMaxLength(20).HasDefaultValue("按产量");
                entity.Property(e => e.TriggerValue).HasColumnName("trigger_value");
                entity.Property(e => e.SampleCount).HasColumnName("sample_count").HasDefaultValue(1);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.ProductCode).HasDatabaseName("idx_quality_samplingrules_product");
            });

            modelBuilder.Entity<QualityBatch>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.BatchCode).HasColumnName("batch_code").HasMaxLength(100).IsRequired();
                entity.Property(e => e.ProductCode).HasColumnName("product_code").HasMaxLength(50).IsRequired();
                entity.Property(e => e.ProductionLine).HasColumnName("production_line").HasMaxLength(50);
                entity.Property(e => e.Quantity).HasColumnName("quantity");
                entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).HasDefaultValue("待检");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.BatchCode).IsUnique().HasDatabaseName("uq_quality_batches_code");
                entity.HasIndex(e => e.ProductCode).HasDatabaseName("idx_quality_batches_product");
                entity.HasMany<QualityTask>()
                    .WithOne(t => t.Batch)
                    .HasForeignKey(t => t.BatchId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany<QualityAnomaly>()
                    .WithOne()
                    .HasForeignKey(a => a.BatchId)
                    .OnDelete(DeleteBehavior.ClientCascade);
            });

            modelBuilder.Entity<QualityTask>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.BatchId).HasColumnName("batch_id");
                entity.Property(e => e.StationId).HasColumnName("station_id");
                entity.Property(e => e.TaskType).HasColumnName("task_type").HasMaxLength(20).HasDefaultValue("常规");
                entity.Property(e => e.AssignedTo).HasColumnName("assigned_to").HasMaxLength(50).IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).HasDefaultValue("待执行");
                entity.Property(e => e.TriggerTime).HasColumnName("trigger_time");
                entity.Property(e => e.StartTime).HasColumnName("start_time");
                entity.Property(e => e.CompleteTime).HasColumnName("complete_time");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.BatchId).HasDatabaseName("idx_quality_tasks_batch");
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_quality_tasks_status");
                entity.HasIndex(e => e.AssignedTo).HasDatabaseName("idx_quality_tasks_assigned");
                entity.HasMany(t => t.Results)
                    .WithOne()
                    .HasForeignKey(r => r.TaskId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany<QualityAnomaly>()
                    .WithOne()
                    .HasForeignKey(a => a.TaskId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<QualityTaskResult>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TaskId).HasColumnName("task_id");
                entity.Property(e => e.CheckItemId).HasColumnName("check_item_id");
                entity.Property(e => e.SampleIndex).HasColumnName("sample_index").HasDefaultValue(1);
                entity.Property(e => e.ResultValue).HasColumnName("result_value").HasMaxLength(500);
                entity.Property(e => e.IsNormal).HasColumnName("is_normal");
                entity.Property(e => e.DefectType).HasColumnName("defect_type").HasMaxLength(100);
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(1000);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.TaskId).HasDatabaseName("idx_quality_taskresults_task");
                entity.HasMany(r => r.Photos)
                    .WithOne()
                    .HasForeignKey(p => p.ResultId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<QualityTaskPhoto>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ResultId).HasColumnName("result_id");
                entity.Property(e => e.PhotoPath).HasColumnName("photo_path").HasMaxLength(500).IsRequired();
                entity.Property(e => e.ThumbnailPath).HasColumnName("thumbnail_path").HasMaxLength(500);
                entity.Property(e => e.UploadedBy).HasColumnName("uploaded_by").HasMaxLength(50).HasDefaultValue("");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.ResultId).HasDatabaseName("idx_quality_taskphotos_result");
            });

            modelBuilder.Entity<QualityAnomaly>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TaskId).HasColumnName("task_id");
                entity.Property(e => e.BatchId).HasColumnName("batch_id");
                entity.Property(e => e.Severity).HasColumnName("severity").HasMaxLength(20).HasDefaultValue("一般");
                entity.Property(e => e.DefectDescription).HasColumnName("defect_description").HasMaxLength(2000);
                entity.Property(e => e.DefectPhotosJson).HasColumnName("defect_photos_json").HasMaxLength(65535);
                entity.Property(e => e.DisposalSuggestion).HasColumnName("disposal_suggestion").HasMaxLength(100);
                entity.Property(e => e.Status).HasColumnName("status").HasMaxLength(20).HasDefaultValue("待处理");
                entity.Property(e => e.SeverityDeadline).HasColumnName("severity_deadline");
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").HasMaxLength(50);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasMany(a => a.Disposals)
                    .WithOne()
                    .HasForeignKey(d => d.AnomalyId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => e.Status).HasDatabaseName("idx_quality_anomalies_status");
                entity.HasIndex(e => e.BatchId).HasDatabaseName("idx_quality_anomalies_batch");
            });

            modelBuilder.Entity<QualityDisposal>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.AnomalyId).HasColumnName("anomaly_id");
                entity.Property(e => e.AssignedTo).HasColumnName("assigned_to").HasMaxLength(50);
                entity.Property(e => e.RootCause).HasColumnName("root_cause").HasMaxLength(500);
                entity.Property(e => e.DisposalAction).HasColumnName("disposal_action").HasMaxLength(100).IsRequired();
                entity.Property(e => e.DisposalResult).HasColumnName("disposal_result").HasMaxLength(2000);
                entity.Property(e => e.CompletedBy).HasColumnName("completed_by").HasMaxLength(50);
                entity.Property(e => e.CompletedAt).HasColumnName("completed_at");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.AnomalyId).HasDatabaseName("idx_quality_disposals_anomaly");
            });

            modelBuilder.Entity<QualityStationInspector>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.StationId).HasColumnName("station_id");
                entity.Property(e => e.EmployeeId).HasColumnName("employee_id").HasMaxLength(50).IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at");
                entity.HasIndex(e => e.StationId).HasDatabaseName("idx_quality_station_inspectors_station");
                entity.HasIndex(e => e.EmployeeId).HasDatabaseName("idx_quality_station_inspectors_employee");
            });

            modelBuilder.Entity<QualityEngineeringType>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.TypeName).HasColumnName("type_name").HasMaxLength(50).IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order");
                entity.HasIndex(e => e.TypeName).IsUnique().HasDatabaseName("idx_quality_eng_types_name");
            });

            modelBuilder.Entity<QualityReferencePhoto>(entity =>
            {
                entity.ToTable("quality_reference_photos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CheckItemId).HasColumnName("check_item_id").IsRequired();
                entity.Property(e => e.PhotoPath).HasColumnName("photo_path").HasMaxLength(500).IsRequired();
                entity.Property(e => e.ThumbnailPath).HasColumnName("thumbnail_path").HasMaxLength(500);
                entity.Property(e => e.PhotoOrder).HasColumnName("photo_order").HasDefaultValue(0);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("datetime").HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(e => e.CheckItemId).HasDatabaseName("idx_ref_photos_check_item");
            });
        }
    }
}
