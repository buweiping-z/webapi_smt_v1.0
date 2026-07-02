# 品质巡检 — 检查项参考图功能设计

> 日期: 2026-07-02 | 状态: 设计完成 | 范围: Web 管理后台

## 概述

在「基础数据→检查项」表格中新增「参考图」列，每个检查项最多上传 3 张指示照片。管理员上传参考图帮助操作人员确认检查位置和标准。手机端显示后续单独实现。

## 技术方案

完全复用 `InspectionPositionPhoto`（设备点检定位照片）的成熟模式。

## 数据库

### 新表 `quality_reference_photos`

| 列名 | 类型 | 说明 |
|------|------|------|
| `id` | INT PK AUTO_INCREMENT | 主键 |
| `check_item_id` | INT NOT NULL | FK → quality_check_items.id |
| `photo_path` | VARCHAR(500) NOT NULL | 原图路径 |
| `thumbnail_path` | VARCHAR(500) | 缩略图路径 |
| `photo_order` | INT DEFAULT 0 | 排序 |
| `created_at` | DATETIME DEFAULT CURRENT_TIMESTAMP | 创建时间 |

- FK 配置 `ON DELETE CASCADE`（工序删除→检查项删除→参考图级联删除）
- 索引：`idx_ref_photos_check_item (check_item_id)`

### 模型 `QualityReferencePhoto`

```csharp
[Table("quality_reference_photos")]
public class QualityReferencePhoto
{
    [Column("id")] public int Id { get; set; }
    [Column("check_item_id")] public int CheckItemId { get; set; }
    [Column("photo_path")] public string PhotoPath { get; set; } = "";
    [Column("thumbnail_path")] public string? ThumbnailPath { get; set; }
    [Column("photo_order")] public int PhotoOrder { get; set; } = 0;
    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

- `QualityCheckItem` 添加导航属性 `public List<QualityReferencePhoto> ReferencePhotos { get; set; } = new();`
- 子实体不加反向导航属性（避免 JSON 循环引用）
- Fluent API 配置级联删除：
  ```csharp
  entity.HasMany(ci => ci.ReferencePhotos)
      .WithOne()
      .HasForeignKey(p => p.CheckItemId)
      .OnDelete(DeleteBehavior.Cascade);
  ```

## API 端点（`QualityController`）

| 方法 | 路由 | 说明 |
|------|------|------|
| POST | `check-items/{id}/reference-photos` | 上传参考图 |
| DELETE | `reference-photos/{photoId}` | 删除参考图 |
| GET | `check-items/{id}/reference-photos` | 查询参考图列表 |

### 上传逻辑（参照 `InspectionController.UploadPositionPhoto`）

1. 验证检查项存在 → `.Include(ci => ci.ReferencePhotos).AsTracking()`
2. 检查数量上限 → `>= 3` 返回错误
3. MIME 类型校验 → JPEG / PNG
4. 魔数校验 → `FF D8 FF` / `89 50 4E 47`
5. 图片解码校验 → `SKBitmap.Decode()`
6. SkiaSharp 生成缩略图（300px 宽）
7. 保存原图 + 缩略图到 `html/quality_reference_photos/{checkItemId}/`
8. 写入 DB 记录

## 前端（`BasicDataView.js`）

### 检查项表格新增列

- 「参考图」列：显示缩略图数量（如 "2/3"）+ 图片预览小图标
- 点击弹出对话框

### 参考图对话框

- 显示已有缩略图（可点击放大）
- 上传按钮（超过 3 张时禁用）
- 每张图有删除按钮（确认提示）
- 上传后即时刷新列表

## 级联删除链路

```
quality_process_stations
  └── ON DELETE CASCADE → quality_check_items
       └── ON DELETE CASCADE → quality_reference_photos
```

`quality_check_items` 的 Fluent API 已配置 `Station → CheckItem` 级联，新增 `CheckItem → ReferencePhoto` 级联加入同一链路。

## 实施概要

| # | 任务 | 文件 |
|---|------|------|
| 1 | 创建模型 + DbSet + Fluent API | Models/QualityReferencePhoto.cs, Data/AppDbContext.cs |
| 2 | 添加导航属性到 QualityCheckItem | Models/QualityCheckItem.cs |
| 3 | 生成 EF Core 迁移 | Migrations/ |
| 4 | 后端上传/删除/查询 API | Controllers/QualityController.cs |
| 5 | 前端表格列 + 对话框 | html/js/views/BasicDataView.js |
| 6 | 编译验证 + 测试 | — |
