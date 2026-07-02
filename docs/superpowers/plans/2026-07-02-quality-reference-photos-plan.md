# 品质巡检检查项参考图 — 实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 为品质巡检检查项增加参考图功能，每检查项最多 3 张，Web 后台可上传/删除/查看

**Architecture:** 完全复用 `InspectionPositionPhoto` 的成熟模式。新增 `quality_reference_photos` 表，`QualityController` 添加 3 个 API 端点，`BasicDataView.js` 检查项表格新增参考图列+对话框

**Tech Stack:** .NET 8.0, EF Core 8.0, MySQL, SkiaSharp, Vue 3 + Element Plus

## Global Constraints

- 每检查项最多 3 张参考图（后端强校验）
- JPEG / PNG 格式，魔数校验 + 图片解码校验
- 最大 5MB，原图 1920px 宽，缩略图 300×300 裁切
- 子实体不加反向导航属性（避免 System.Text.Json 循环引用）
- 数据库 `ON DELETE CASCADE`（工序删除→检查项→参考图级联）
- 文件存储到 `html/quality_reference_photos/{checkItemId}/`

---

### Task 1: 创建模型 + DbSet + Fluent API + 导航属性

**Files:**
- Create: `Models/QualityReferencePhoto.cs`
- Modify: `Models/QualityCheckItem.cs` (添加导航属性)
- Modify: `Data/AppDbContext.cs` (添加 DbSet + Fluent API 级联配置)

**Interfaces:**
- Produces: `QualityReferencePhoto` 实体类，包含 `Id, CheckItemId, PhotoPath, ThumbnailPath, PhotoOrder, CreatedAt`
- Produces: `QualityCheckItem.ReferencePhotos` 导航属性 `List<QualityReferencePhoto>`
- Produces: `AppDbContext.QualityReferencePhotos` DbSet + Fluent API cascade

- [ ] **Step 1: 创建 `Models/QualityReferencePhoto.cs`**

```csharp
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
```

- [ ] **Step 2: 在 `Models/QualityCheckItem.cs` 添加导航属性**

在 `QualityCheckItem` 类的末尾（`created_at` 属性之后，闭合 `}` 之前）添加：

```csharp
        public List<QualityReferencePhoto> ReferencePhotos { get; set; } = new();
```

- [ ] **Step 3: 在 `Data/AppDbContext.cs` 添加 DbSet**

在品质巡检 DbSet 区域末尾（`QualityEngineeringTypes` 之后）添加：

```csharp
        public DbSet<QualityReferencePhoto> QualityReferencePhotos { get; set; }
```

- [ ] **Step 4: 在 `Data/AppDbContext.cs` 添加 Fluent API 配置**

在 `QualityEngineeringType` 配置块之后、`OnModelCreating` 闭合 `}` 之前添加：

```csharp
            modelBuilder.Entity<QualityReferencePhoto>(entity =>
            {
                entity.ToTable("quality_reference_photos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CheckItemId).HasColumnName("check_item_id").IsRequired();
                entity.Property(e => e.PhotoPath).HasColumnName("photo_path").HasMaxLength(500).IsRequired();
                entity.Property(e => e.ThumbnailPath).HasColumnName("thumbnail_path").HasMaxLength(500);
                entity.Property(e => e.PhotoOrder).HasColumnName("photo_order").HasDefaultValue(0);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(e => e.CheckItemId).HasDatabaseName("idx_ref_photos_check_item");
            });
```

并在 `QualityCheckItem` 配置块中添加级联：

在 `entity.HasIndex(e => e.StationId)...` 之后添加：

```csharp
                entity.HasMany(ci => ci.ReferencePhotos)
                    .WithOne()
                    .HasForeignKey(p => p.CheckItemId)
                    .OnDelete(DeleteBehavior.Cascade);
```

- [ ] **Step 5: 编译验证**

```bash
dotnet build
```

Expected: 0 errors

- [ ] **Step 6: 提交**

```bash
git add Models/QualityReferencePhoto.cs Models/QualityCheckItem.cs Data/AppDbContext.cs
git commit -m "feat: 添加 QualityReferencePhoto 模型 + DbSet + 级联配置

Co-Authored-By: Claude <noreply@anthropic.com>"
```

---

### Task 2: EF Core 迁移

**Files:**
- Create: `Migrations/<timestamp>_AddQualityReferencePhotos.cs`
- Modify: `Migrations/AppDbContextModelSnapshot.cs`

**Interfaces:**
- Consumes: `QualityReferencePhoto` 模型 + `QualityCheckItem.ReferencePhotos` 导航属性 + Fluent API 级联配置（Task 1）
- Produces: DB 表 `quality_reference_photos`，含 FK + 索引 + ON DELETE CASCADE

- [ ] **Step 1: 生成迁移**

```bash
dotnet ef migrations add AddQualityReferencePhotos
```

- [ ] **Step 2: 检查迁移内容**

确认 Up() 包含：
- `CREATE TABLE quality_reference_photos`
- FK `check_item_id → quality_check_items.id` ON DELETE CASCADE
- Index `idx_ref_photos_check_item`

- [ ] **Step 3: 应用迁移**

停止正在运行的 `dotnet run` 进程后：

```bash
dotnet ef database update
```

Expected: 成功创建表

- [ ] **Step 4: 提交**

```bash
git add Migrations/
git commit -m "feat: EF 迁移 — 创建 quality_reference_photos 表（级联删除）

Co-Authored-By: Claude <noreply@anthropic.com>"
```

---

### Task 3: 后端 API — 上传/删除/查询

**Files:**
- Modify: `Controllers/QualityController.cs` (在 `check-items` 区域之后添加 3 个端点)

**Interfaces:**
- Consumes: `QualityReferencePhoto` 模型, `QualityCheckItem.ReferencePhotos` 导航属性
- Produces:
  - `POST check-items/{id}/reference-photos` — multipart/form-data, 返回 `{ id, photoPath, thumbnailPath }`
  - `DELETE reference-photos/{photoId}` — 返回 `{ success, message }`
  - `GET check-items/{id}/reference-photos` — 返回 `[{ id, photoPath, thumbnailPath, photoOrder }]`

- [ ] **Step 1: 在 `QualityController.cs` 末尾（Seed 方法之前）添加「参考图管理」区域**

三个端点代码：

**上传参考图：**

```csharp
        // ==================== 检查项参考图 ====================

        [HttpPost("check-items/{id}/reference-photos")]
        [RequestSizeLimit(5_242_880)] // 5MB
        public async Task<IActionResult> UploadReferencePhoto(int id, IFormFile file)
        {
            var checkItem = await _context.QualityCheckItems
                .Include(ci => ci.ReferencePhotos)
                .AsTracking()
                .FirstOrDefaultAsync(ci => ci.Id == id);

            if (checkItem == null)
                return NotFound(new { success = false, message = $"检查项 {id} 不存在" });

            if (checkItem.ReferencePhotos.Count >= 3)
                return BadRequest(new { success = false, message = "每个检查项最多上传3张参考图" });

            if (file == null || file.Length == 0)
                return BadRequest(new { success = false, message = "请选择照片文件" });

            if (file.Length > 5_242_880)
                return BadRequest(new { success = false, message = "照片文件不能超过5MB" });

            var allowedTypes = new[] { "image/jpeg", "image/png" };
            if (!allowedTypes.Contains(file.ContentType.ToLower()))
                return BadRequest(new { success = false, message = "仅支持 JPEG / PNG 格式" });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            ms.Position = 0;

            var magic = new byte[4];
            ms.Read(magic, 0, 4);
            ms.Position = 0;

            bool validMagic = (magic[0] == 0xFF && magic[1] == 0xD8 && magic[2] == 0xFF)
                           || (magic[0] == 0x89 && magic[1] == 0x50 && magic[2] == 0x4E && magic[3] == 0x47);
            if (!validMagic)
                return BadRequest(new { success = false, message = "文件格式校验失败，请上传真实的 JPEG/PNG 图片" });

            SKBitmap? bitmap;
            try { bitmap = SKBitmap.Decode(ms); }
            catch { return BadRequest(new { success = false, message = "无法解码图片，文件可能已损坏" }); }
            if (bitmap == null) return BadRequest(new { success = false, message = "无法解码图片" });

            var photosRoot = Path.Combine(_env.WebRootPath, "quality_reference_photos", id.ToString());
            Directory.CreateDirectory(photosRoot);

            var photo = new QualityReferencePhoto
            {
                CheckItemId = id,
                PhotoPath = "",
                ThumbnailPath = "",
                PhotoOrder = 0,
                CreatedAt = DateTime.UtcNow
            };

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.QualityReferencePhotos.Add(photo);
                await _context.SaveChangesAsync();

                var fileName = $"{photo.Id}.jpg";
                var thumbName = $"{photo.Id}_thumb.jpg";

                var maxWidth = 1920;
                var resized = bitmap.Width > maxWidth
                    ? ResizeToMaxWidth(bitmap, maxWidth)
                    : bitmap.Copy();

                var photoPath = Path.Combine(photosRoot, fileName);
                using (var fs = new FileStream(photoPath, FileMode.Create))
                {
                    using var data = resized.Encode(SKEncodedImageFormat.Jpeg, 85);
                    data.SaveTo(fs);
                }

                using var thumbBitmap = CropCenter(resized, 300, 300);
                var thumbPath = Path.Combine(photosRoot, thumbName);
                using (var fs = new FileStream(thumbPath, FileMode.Create))
                {
                    using var data = thumbBitmap.Encode(SKEncodedImageFormat.Jpeg, 85);
                    data.SaveTo(fs);
                }

                resized.Dispose();
                bitmap.Dispose();

                photo.PhotoPath = $"/quality_reference_photos/{id}/{fileName}";
                photo.ThumbnailPath = $"/quality_reference_photos/{id}/{thumbName}";
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return Ok(new { id = photo.Id, photoPath = photo.PhotoPath, thumbnailPath = photo.ThumbnailPath, message = "参考图上传成功" });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
```

**删除参考图：**

```csharp
        [HttpDelete("reference-photos/{photoId}")]
        public async Task<IActionResult> DeleteReferencePhoto(int photoId)
        {
            var photo = await _context.QualityReferencePhotos.AsTracking().FirstOrDefaultAsync(p => p.Id == photoId);
            if (photo == null) return NotFound(new { success = false, message = "参考图不存在" });

            // 删除磁盘文件（先删 DB 行，再删磁盘文件）
            _context.QualityReferencePhotos.Remove(photo);
            await _context.SaveChangesAsync();

            try
            {
                var fullPath = Path.Combine(_env.WebRootPath, photo.PhotoPath.TrimStart('/'));
                if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
                var thumbPath = Path.Combine(_env.WebRootPath, photo.ThumbnailPath?.TrimStart('/') ?? "");
                if (!string.IsNullOrEmpty(thumbPath) && System.IO.File.Exists(thumbPath)) System.IO.File.Delete(thumbPath);
            }
            catch { /* 文件删除失败不影响 DB 结果 */ }

            return Ok(new { success = true, message = "参考图已删除" });
        }
```

**查询参考图列表：**

```csharp
        [HttpGet("check-items/{id}/reference-photos")]
        public async Task<IActionResult> GetReferencePhotos(int id)
        {
            var photos = await _context.QualityReferencePhotos
                .AsNoTracking()
                .Where(p => p.CheckItemId == id)
                .OrderBy(p => p.PhotoOrder)
                .ToListAsync();
            return Ok(photos);
        }
```

- [ ] **Step 2: 编译验证**

```bash
dotnet build
```

Expected: 0 errors

- [ ] **Step 3: 提交**

```bash
git add Controllers/QualityController.cs
git commit -m "feat: 检查项参考图 API — 上传/删除/查询

Co-Authored-By: Claude <noreply@anthropic.com>"
```

---

### Task 4: 前端 — 检查项表格参考图列 + 对话框

**Files:**
- Modify: `html/js/views/BasicDataView.js` (表格列 + 对话框 + data + methods)

**Interfaces:**
- Consumes: `api.get('/check-items/' + id + '/reference-photos')`, `api.upload(...)`, `api.delete('/reference-photos/' + photoId)`
- Produces: 检查项表格新增「参考图」列，点击弹出对话框支持上传/删除/预览

- [ ] **Step 1: 在检查项表格 `<el-table>` 中添加「参考图」列**

在「YOLO标签」列（`expectedDetections`）之前插入：

```html
                        <el-table-column label="参考图" width="100" align="center">
                            <template #default="{row}">
                                <el-button size="small" @click="openRefPhotoDialog(row)">
                                    📷 {{ (row.referencePhotos || []).length }}/3
                                </el-button>
                            </template>
                        </el-table-column>
```

- [ ] **Step 2: 在模板末尾（抽检规则对话框之后）添加参考图对话框**

```html
            <!-- 参考图对话框 -->
            <el-dialog :append-to-body="false" v-model="showRefPhotoDialog" title="参考图管理" width="650px">
                <div v-if="refPhotoCheckItemName" style="margin-bottom:12px;color:#606266">
                    检查项：<strong>{{ refPhotoCheckItemName }}</strong>
                </div>
                <div style="display:flex;gap:12px;flex-wrap:wrap;margin-bottom:16px">
                    <div v-for="(p, idx) in refPhotos" :key="p.id" style="position:relative;width:180px">
                        <img :src="qcApiBase + p.thumbnailPath" style="width:180px;height:180px;object-fit:cover;border-radius:8px;cursor:pointer"
                            @click="previewRefPhoto(p)" />
                        <el-button size="small" type="danger" circle
                            style="position:absolute;top:-8px;right:-8px"
                            @click="deleteRefPhoto(p, idx)">✕</el-button>
                    </div>
                    <div v-if="refPhotos.length < 3" style="width:180px;height:180px;border:2px dashed #dcdfe6;border-radius:8px;display:flex;align-items:center;justify-content:center;cursor:pointer"
                        @click="$refs.refPhotoInput.click()">
                        <span style="color:#999;font-size:32px">+</span>
                    </div>
                </div>
                <input ref="refPhotoInput" type="file" accept="image/jpeg,image/png" style="display:none"
                    @change="uploadRefPhoto" />
                <template #footer>
                    <el-button @click="showRefPhotoDialog=false">关闭</el-button>
                </template>
            </el-dialog>
```

- [ ] **Step 3: 添加 data 属性**

在 `data()` 返回对象中添加：

```javascript
            showRefPhotoDialog: false, refPhotoCheckItemId: null, refPhotoCheckItemName: '',
            refPhotos: [], qcApiBase: window.__QC_API__
```

- [ ] **Step 4: 添加 methods**

在 `methods` 对象中添加以下方法：

```javascript
        async openRefPhotoDialog(row) {
            this.refPhotoCheckItemId = row.id;
            this.refPhotoCheckItemName = row.itemName;
            await this.loadRefPhotos();
            this.showRefPhotoDialog = true;
        },
        async loadRefPhotos() {
            try {
                const res = await api.get('/check-items/' + this.refPhotoCheckItemId + '/reference-photos');
                this.refPhotos = Array.isArray(res) ? res : (res.items || []);
            } catch (e) { this.refPhotos = []; }
        },
        async uploadRefPhoto(e) {
            const file = e.target.files[0];
            if (!file) return;
            const formData = new FormData();
            formData.append('file', file);
            try {
                await axios.post(window.__QC_API__ + '/api/quality/check-items/' + this.refPhotoCheckItemId + '/reference-photos', formData, {
                    headers: { 'Content-Type': 'multipart/form-data' }
                });
                ElementPlus.ElMessage.success('参考图上传成功');
                await this.loadRefPhotos();
            } catch (err) {
                ElementPlus.ElMessage.error(err.response?.data?.message || '上传失败');
            }
            e.target.value = '';
        },
        async deleteRefPhoto(photo, idx) {
            try {
                await ElementPlus.ElMessageBox.confirm('确认删除该参考图？', '提示', { type: 'warning' });
                await api.delete('/reference-photos', photo.id);
                ElementPlus.ElMessage.success('已删除');
                await this.loadRefPhotos();
            } catch (e) {
                if (e !== 'cancel') ElementPlus.ElMessage.error('删除失败');
            }
        },
        previewRefPhoto(photo) {
            window.open(window.__QC_API__ + photo.photoPath, '_blank');
        }
```

- [ ] **Step 5: 修改 `loadCheckItems` 方法以包含参考图数量**

在 `loadCheckItems()` 返回数据后，为每行注入 `referencePhotos` 计数：

在 `this.checkItems = res.items || [];` 之后添加：

```javascript
            // 加载参考图计数
            for (const ci of this.checkItems) {
                try {
                    const refs = await api.get('/check-items/' + ci.id + '/reference-photos');
                    ci.referencePhotos = Array.isArray(refs) ? refs : (refs.items || []);
                } catch (e) { ci.referencePhotos = []; }
            }
```

- [ ] **Step 6: 提交**

```bash
git add html/js/views/BasicDataView.js
git commit -m "feat: 检查项参考图 — 表格列 + 上传/删除/预览对话框

Co-Authored-By: Claude <noreply@anthropic.com>"
```

---

### Task 5: 端到端验证

- [ ] **Step 1: 编译验证**

```bash
dotnet build
```

Expected: 0 errors, 0 new warnings

- [ ] **Step 2: 验证数据库**

```bash
dotnet ef database update
```

Expected: Already up-to-date

- [ ] **Step 3: 启动服务**

```bash
dotnet run
```

- [ ] **Step 4: 功能测试**

1. 打开 `http://localhost:8800/quality.html` → 登录 → 基础数据 → 检查项
2. 选择工序，确认「参考图」列显示 "📷 0/3"
3. 点击按钮 → 上传一张 JPG 图片 → 确认缩略图显示
4. 点击缩略图 → 确认新窗口打开原图
5. 点击 ✕ 删除 → 确认删除成功
6. 尝试上传第 4 张 → 确认提示"最多3张"
7. 上传非图片文件 → 确认格式校验提示

- [ ] **Step 5: 提交**

```bash
git add -A
git commit -m "chore: 参考图功能端到端验证完成

Co-Authored-By: Claude <noreply@anthropic.com>"
```
