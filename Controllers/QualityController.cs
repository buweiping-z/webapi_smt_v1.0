using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using webapi.Data;
using webapi.Models;

namespace webapi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class QualityController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IWebHostEnvironment _env;

        public QualityController(AppDbContext context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        // ==================== 产品型号 CRUD ====================

        [HttpGet("products")]
        public async Task<IActionResult> GetProducts(int page = 1, int pageSize = 100)
        {
            var query = _context.QualityProducts.AsNoTracking();
            var totalCount = await query.CountAsync();
            var items = await query.OrderByDescending(p => p.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
            return Ok(new { Items = items, Page = page, PageSize = pageSize, TotalCount = totalCount });
        }

        [HttpGet("products/{id}")]
        public async Task<IActionResult> GetProduct(int id)
        {
            var product = await _context.QualityProducts
                .Include(p => p.Stations)
                .FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { success = false, message = "产品不存在" });
            return Ok(product);
        }

        [HttpPost("products")]
        public async Task<IActionResult> CreateProduct([FromBody] CreateProductRequest request)
        {
            if (string.IsNullOrEmpty(request.ProductCode))
                return BadRequest(new { success = false, message = "产品型号不能为空" });

            var existing = await _context.QualityProducts.AnyAsync(p => p.ProductCode == request.ProductCode);
            if (existing)
                return BadRequest(new { success = false, message = "产品型号已存在" });

            var product = new QualityProduct
            {
                ProductCode = request.ProductCode,
                ProductName = request.ProductName ?? ""
            };
            _context.QualityProducts.Add(product);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, id = product.Id, message = "产品创建成功" });
        }

        [HttpPut("products/{id}")]
        public async Task<IActionResult> UpdateProduct(int id, [FromBody] UpdateProductRequest request)
        {
            var product = await _context.QualityProducts.AsTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { success = false, message = "产品不存在" });

            if (!string.IsNullOrEmpty(request.ProductCode) && request.ProductCode != product.ProductCode)
            {
                var existing = await _context.QualityProducts.AnyAsync(p => p.ProductCode == request.ProductCode);
                if (existing) return BadRequest(new { success = false, message = "产品型号已存在" });
                product.ProductCode = request.ProductCode;
            }
            if (!string.IsNullOrEmpty(request.ProductName))
                product.ProductName = request.ProductName;

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "产品更新成功" });
        }

        [HttpDelete("products/{id}")]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var product = await _context.QualityProducts.AsTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { success = false, message = "产品不存在" });

            var stationCount = await _context.QualityProcessStations.CountAsync(s => s.ProductCode == product.ProductCode);
            var ruleCount = await _context.QualitySamplingRules.CountAsync(r => r.ProductCode == product.ProductCode);
            var batchCount = await _context.QualityBatches.CountAsync(b => b.ProductCode == product.ProductCode);
            if (stationCount > 0 || ruleCount > 0 || batchCount > 0)
                return BadRequest(new { success = false, message = $"该产品关联了 {stationCount} 个工序、{ruleCount} 条抽检规则、{batchCount} 个批次，请先删除关联数据" });

            _context.QualityProducts.Remove(product);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "产品删除成功" });
        }

        // ==================== 工序/检验点 CRUD ====================

        [HttpGet("stations")]
        public async Task<IActionResult> GetStations(string? productCode = null)
        {
            var query = _context.QualityProcessStations.AsNoTracking();
            if (!string.IsNullOrEmpty(productCode))
                query = query.Where(s => s.ProductCode == productCode);
            var stations = await query.OrderBy(s => s.ProductCode).ThenBy(s => s.StationOrder).ToListAsync();

            var stationIds = stations.Select(s => s.Id).ToList();
            var inspectorMappings = await _context.QualityStationInspectors
                .Where(si => stationIds.Contains(si.StationId))
                .ToListAsync();

            var inspectorIds = inspectorMappings.Select(si => si.EmployeeId).Distinct().ToList();
            var inspectors = await _context.QualifiedInspectors
                .Where(qi => inspectorIds.Contains(qi.EmployeeId))
                .ToListAsync();

            var engTypes = await _context.QualityEngineeringTypes.AsNoTracking().ToListAsync();

            var result = stations.Select(s => new
            {
                id = s.Id,
                productCode = s.ProductCode,
                stationName = s.StationName,
                stationOrder = s.StationOrder,
                engineeringTypeId = s.EngineeringTypeId,
                engineeringTypeName = engTypes.FirstOrDefault(e => e.Id == s.EngineeringTypeId)?.TypeName ?? "",
                requirePhoto = s.RequirePhoto,
                createdAt = s.CreatedAt,
                checkItems = new List<object>(),
                inspectors = inspectorMappings
                    .Where(si => si.StationId == s.Id)
                    .Select(si => new
                    {
                        id = si.Id,
                        employeeId = si.EmployeeId,
                        lastName = inspectors.FirstOrDefault(qi => qi.EmployeeId == si.EmployeeId)?.LastName ?? ""
                    }).ToList()
            }).ToList();

            return Ok(result);
        }

        [HttpGet("stations/{id}")]
        public async Task<IActionResult> GetStation(int id)
        {
            var station = await _context.QualityProcessStations
                .Include(s => s.CheckItems)
                .FirstOrDefaultAsync(s => s.Id == id);
            if (station == null) return NotFound(new { success = false, message = "工序不存在" });
            return Ok(station);
        }

        [HttpPost("stations")]
        public async Task<IActionResult> CreateStation([FromBody] CreateStationRequest request)
        {
            // 排序自动递增：同基板下取最大排序+1
            int order = request.StationOrder;
            if (order <= 0)
            {
                var maxOrder = await _context.QualityProcessStations
                    .Where(s => s.ProductCode == request.ProductCode)
                    .MaxAsync(s => (int?)s.StationOrder) ?? 0;
                order = maxOrder + 1;
            }

            var station = new QualityProcessStation
            {
                ProductCode = request.ProductCode,
                StationName = request.StationName,
                StationOrder = order,
                EngineeringTypeId = request.EngineeringTypeId,
                RequirePhoto = request.RequirePhoto
            };
            _context.QualityProcessStations.Add(station);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, id = station.Id, message = "工序创建成功" });
        }

        [HttpPut("stations/{id}")]
        public async Task<IActionResult> UpdateStation(int id, [FromBody] UpdateStationRequest request)
        {
            var station = await _context.QualityProcessStations.AsTracking().FirstOrDefaultAsync(s => s.Id == id);
            if (station == null) return NotFound(new { success = false, message = "工序不存在" });

            if (!string.IsNullOrEmpty(request.ProductCode) && request.ProductCode != station.ProductCode)
            {
                station.ProductCode = request.ProductCode;
            }
            if (!string.IsNullOrEmpty(request.StationName)) station.StationName = request.StationName;
            if (request.StationOrder.HasValue) station.StationOrder = request.StationOrder.Value;
            station.EngineeringTypeId = request.EngineeringTypeId;
            station.RequirePhoto = request.RequirePhoto;

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "工序更新成功" });
        }

        [HttpDelete("stations/{id}")]
        public async Task<IActionResult> DeleteStation(int id)
        {
            var station = await _context.QualityProcessStations.AsTracking().FirstOrDefaultAsync(s => s.Id == id);
            if (station == null) return NotFound(new { success = false, message = "工序不存在" });

            var taskCount = await _context.QualityTasks.CountAsync(t => t.StationId == id);
            if (taskCount > 0)
                return BadRequest(new { success = false, message = $"该工序关联了 {taskCount} 个任务，请先删除关联数据" });

            // 数据库级联 ON DELETE CASCADE 自动删除检查项和巡检员分配
            _context.QualityProcessStations.Remove(station);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "工序及其检查项、巡检员分配已删除" });
        }

        // ==================== 工程类型 CRUD ====================

        [HttpGet("engineering-types")]
        public async Task<IActionResult> GetEngineeringTypes()
        {
            var types = await _context.QualityEngineeringTypes
                .AsNoTracking()
                .OrderBy(t => t.SortOrder)
                .ToListAsync();
            return Ok(types);
        }

        [HttpPost("engineering-types")]
        public async Task<IActionResult> CreateEngineeringType([FromBody] CreateEngineeringTypeRequest request)
        {
            var existing = await _context.QualityEngineeringTypes.AnyAsync(t => t.TypeName == request.TypeName);
            if (existing)
                return BadRequest(new { success = false, message = "该工程名称已存在" });

            var maxOrder = await _context.QualityEngineeringTypes.MaxAsync(t => (int?)t.SortOrder) ?? 0;
            var type = new QualityEngineeringType
            {
                TypeName = request.TypeName,
                SortOrder = maxOrder + 1,
                InspectionFrequency = request.InspectionFrequency > 0 ? request.InspectionFrequency : 1
            };
            _context.QualityEngineeringTypes.Add(type);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, id = type.Id, message = "工程类型创建成功" });
        }

        [HttpPut("engineering-types/{id}")]
        public async Task<IActionResult> UpdateEngineeringType(int id, [FromBody] CreateEngineeringTypeRequest request)
        {
            var type = await _context.QualityEngineeringTypes.AsTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (type == null) return NotFound(new { success = false, message = "工程类型不存在" });

            if (!string.IsNullOrEmpty(request.TypeName)) type.TypeName = request.TypeName;
            if (request.InspectionFrequency > 0) type.InspectionFrequency = request.InspectionFrequency;

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "工程类型更新成功" });
        }

        [HttpDelete("engineering-types/{id}")]
        public async Task<IActionResult> DeleteEngineeringType(int id)
        {
            var hasStations = await _context.QualityProcessStations.AnyAsync(s => s.EngineeringTypeId == id);
            if (hasStations)
                return BadRequest(new { success = false, message = "该工程类型已有关联工序，无法删除" });

            var type = await _context.QualityEngineeringTypes.AsTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (type == null) return NotFound(new { success = false, message = "工程类型不存在" });

            _context.QualityEngineeringTypes.Remove(type);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "工程类型删除成功" });
        }

        // ==================== 工序巡检员管理 ====================

        [HttpGet("inspectors")]
        public async Task<IActionResult> GetAllQualifiedInspectors()
        {
            var inspectors = await _context.QualifiedInspectors
                .AsNoTracking()
                .ToListAsync();
            return Ok(inspectors);
        }

        [HttpGet("station-inspectors")]
        public async Task<IActionResult> GetStationInspectors(int? stationId = null)
        {
            var query = _context.QualityStationInspectors.AsNoTracking();
            if (stationId.HasValue)
                query = query.Where(si => si.StationId == stationId.Value);

            var items = await query.ToListAsync();

            var inspectorIds = items.Select(si => si.EmployeeId).Distinct().ToList();
            var inspectors = await _context.QualifiedInspectors
                .Where(qi => inspectorIds.Contains(qi.EmployeeId))
                .ToListAsync();

            var result = items.Select(si => new
            {
                id = si.Id,
                stationId = si.StationId,
                employeeId = si.EmployeeId,
                lastName = inspectors.FirstOrDefault(qi => qi.EmployeeId == si.EmployeeId)?.LastName ?? "",
                createdAt = si.CreatedAt
            }).ToList();

            return Ok(result);
        }

        [HttpPost("station-inspectors")]
        public async Task<IActionResult> AddStationInspector([FromBody] AddStationInspectorRequest request)
        {
            var inspector = await _context.QualifiedInspectors
                .AsNoTracking()
                .FirstOrDefaultAsync(qi => qi.EmployeeId == request.EmployeeId.ToUpperInvariant());
            if (inspector == null)
                return BadRequest(new { success = false, message = "工号不在合格巡检员名单中" });

            var existing = await _context.QualityStationInspectors
                .AnyAsync(si => si.StationId == request.StationId && si.EmployeeId == request.EmployeeId.ToUpperInvariant());
            if (existing)
                return BadRequest(new { success = false, message = "该巡检员已分配到此工序" });

            var mapping = new QualityStationInspector
            {
                StationId = request.StationId,
                EmployeeId = request.EmployeeId.ToUpperInvariant()
            };
            _context.QualityStationInspectors.Add(mapping);
            await _context.SaveChangesAsync();

            // 将该工序的待执行任务更新为第一个巡检员
            await SyncPendingTasksToInspector(request.StationId);

            return Ok(new { success = true, id = mapping.Id, message = "已分配巡检员，待执行任务已同步更新" });
        }

        [HttpDelete("station-inspectors/{id}")]
        public async Task<IActionResult> RemoveStationInspector(int id)
        {
            var mapping = await _context.QualityStationInspectors.AsTracking().FirstOrDefaultAsync(si => si.Id == id);
            if (mapping == null) return NotFound(new { success = false, message = "记录不存在" });

            var stationId = mapping.StationId;
            _context.QualityStationInspectors.Remove(mapping);
            await _context.SaveChangesAsync();

            // 移除后重新分配待执行任务
            await SyncPendingTasksToInspector(stationId);

            return Ok(new { success = true, message = "已移除巡检员，待执行任务已同步更新" });
        }

        /// <summary>将指定工序的所有待执行任务指派给第一个巡检员（无巡检员则回退 WEB）</summary>
        private async Task SyncPendingTasksToInspector(int stationId)
        {
            var firstInspector = await _context.QualityStationInspectors
                .AsNoTracking()
                .Where(si => si.StationId == stationId)
                .OrderBy(si => si.Id)
                .FirstOrDefaultAsync();

            var assignedTo = firstInspector?.EmployeeId ?? "WEB";

            var pendingTasks = await _context.QualityTasks.AsTracking()
                .Where(t => t.StationId == stationId && t.Status == "待执行")
                .ToListAsync();

            foreach (var task in pendingTasks)
                task.AssignedTo = assignedTo;

            if (pendingTasks.Count > 0)
                await _context.SaveChangesAsync();
        }

        // ==================== 检查项 CRUD ====================

        [HttpGet("check-items")]
        public async Task<IActionResult> GetCheckItems(int? stationId = null)
        {
            var query = _context.QualityCheckItems.AsNoTracking();
            if (stationId.HasValue)
                query = query.Where(i => i.StationId == stationId.Value);
            var items = await query
                .Include(ci => ci.ReferencePhotos)
                .OrderBy(i => i.StationId).ThenBy(i => i.SortOrder)
                .ToListAsync();
            return Ok(items);
        }

        [HttpPost("check-items")]
        public async Task<IActionResult> CreateCheckItem([FromBody] CreateCheckItemRequest request)
        {
            var item = new QualityCheckItem
            {
                StationId = request.StationId,
                ItemName = request.ItemName,
                ItemCategory = request.ItemCategory ?? "外观",
                CheckType = request.CheckType ?? "判定",
                Unit = request.Unit,
                NormalMin = request.NormalMin,
                NormalMax = request.NormalMax,
                RequirePhoto = request.RequirePhoto,
                SortOrder = request.SortOrder,
                ExpectedDetections = request.ExpectedDetections
            };
            _context.QualityCheckItems.Add(item);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, id = item.Id, message = "检查项创建成功" });
        }

        [HttpPost("check-items/batch")]
        public async Task<IActionResult> BatchCreateCheckItems([FromBody] BatchCreateCheckItemsRequest request)
        {
            var items = request.Items.Select(i => new QualityCheckItem
            {
                StationId = request.StationId,
                ItemName = i.ItemName,
                ItemCategory = i.ItemCategory ?? "外观",
                CheckType = i.CheckType ?? "判定",
                Unit = i.Unit,
                NormalMin = i.NormalMin,
                NormalMax = i.NormalMax,
                RequirePhoto = i.RequirePhoto,
                SortOrder = i.SortOrder
            }).ToList();
            _context.QualityCheckItems.AddRange(items);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, count = items.Count, message = $"批量创建 {items.Count} 条检查项成功" });
        }

        [HttpPut("check-items/{id}")]
        public async Task<IActionResult> UpdateCheckItem(int id, [FromBody] UpdateCheckItemRequest request)
        {
            var item = await _context.QualityCheckItems.AsTracking().FirstOrDefaultAsync(i => i.Id == id);
            if (item == null) return NotFound(new { success = false, message = "检查项不存在" });

            if (!string.IsNullOrEmpty(request.ItemName)) item.ItemName = request.ItemName;
            if (!string.IsNullOrEmpty(request.ItemCategory)) item.ItemCategory = request.ItemCategory;
            if (!string.IsNullOrEmpty(request.CheckType)) item.CheckType = request.CheckType;
            if (!string.IsNullOrEmpty(request.Unit)) item.Unit = request.Unit;
            if (request.NormalMin.HasValue) item.NormalMin = request.NormalMin.Value;
            if (request.NormalMax.HasValue) item.NormalMax = request.NormalMax.Value;
            if (request.RequirePhoto.HasValue) item.RequirePhoto = request.RequirePhoto.Value;
            if (request.SortOrder.HasValue) item.SortOrder = request.SortOrder.Value;
            if (!string.IsNullOrEmpty(request.ExpectedDetections)) item.ExpectedDetections = request.ExpectedDetections;

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "检查项更新成功" });
        }

        [HttpDelete("check-items/{id}")]
        public async Task<IActionResult> DeleteCheckItem(int id)
        {
            var item = await _context.QualityCheckItems.AsTracking().FirstOrDefaultAsync(i => i.Id == id);
            if (item == null) return NotFound(new { success = false, message = "检查项不存在" });

            _context.QualityCheckItems.Remove(item);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "检查项删除成功" });
        }

        // ==================== 抽检规则 CRUD ====================

        [HttpGet("sampling-rules")]
        public async Task<IActionResult> GetSamplingRules(string? productCode = null)
        {
            var query = _context.QualitySamplingRules.AsNoTracking();
            if (!string.IsNullOrEmpty(productCode))
                query = query.Where(r => r.ProductCode == productCode);
            var items = await query.ToListAsync();
            return Ok(items);
        }

        [HttpPost("sampling-rules")]
        public async Task<IActionResult> CreateSamplingRule([FromBody] CreateSamplingRuleRequest request)
        {
            var rule = new QualitySamplingRule
            {
                ProductCode = request.ProductCode,
                TriggerType = request.TriggerType ?? "按产量",
                TriggerValue = request.TriggerValue,
                SampleCount = request.SampleCount
            };
            _context.QualitySamplingRules.Add(rule);
            await _context.SaveChangesAsync();

            // 为新规则关联的活跃批次生成任务
            var activeBatches = await _context.QualityBatches.AsTracking()
                .Where(b => b.ProductCode == rule.ProductCode && (b.Status == "待检" || b.Status == "检验中"))
                .ToListAsync();
            int totalGenerated = 0;
            foreach (var batch in activeBatches)
            {
                var (generated, _) = await RegenerateTasksForBatch(batch, null, clearPending: false);
                totalGenerated += generated;
            }
            if (totalGenerated > 0)
                await _context.SaveChangesAsync();

            return Ok(new { success = true, id = rule.Id, message = $"抽检规则创建成功，为 {activeBatches.Count} 个批次生成了 {totalGenerated} 个任务" });
        }

        [HttpPut("sampling-rules/{id}")]
        public async Task<IActionResult> UpdateSamplingRule(int id, [FromBody] UpdateSamplingRuleRequest request)
        {
            var rule = await _context.QualitySamplingRules.AsTracking().FirstOrDefaultAsync(r => r.Id == id);
            if (rule == null) return NotFound(new { success = false, message = "规则不存在" });

            var oldProductCode = rule.ProductCode;
            if (!string.IsNullOrEmpty(request.ProductCode)) rule.ProductCode = request.ProductCode;
            if (!string.IsNullOrEmpty(request.TriggerType)) rule.TriggerType = request.TriggerType;
            if (request.TriggerValue.HasValue) rule.TriggerValue = request.TriggerValue.Value;
            if (request.SampleCount.HasValue) rule.SampleCount = request.SampleCount.Value;

            await _context.SaveChangesAsync();

            // 为受影响的活跃批次重新生成任务（删除待执行任务 → 按新规则重建）
            // 如果 ProductCode 变更了，旧产品也要重置
            var affectedProducts = new HashSet<string> { rule.ProductCode };
            if (!string.IsNullOrEmpty(oldProductCode) && oldProductCode != rule.ProductCode)
                affectedProducts.Add(oldProductCode);
            var activeBatches = await _context.QualityBatches.AsTracking()
                .Where(b => affectedProducts.Contains(b.ProductCode) && (b.Status == "待检" || b.Status == "检验中"))
                .ToListAsync();

            int totalGenerated = 0, totalCleared = 0;
            foreach (var batch in activeBatches)
            {
                var (generated, cleared) = await RegenerateTasksForBatch(batch, null, clearPending: true);
                totalGenerated += generated;
                totalCleared += cleared;
            }
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = $"抽检规则已更新，为 {activeBatches.Count} 个活跃批次清除了 {totalCleared} 个旧任务、生成了 {totalGenerated} 个新任务" });
        }

        [HttpDelete("sampling-rules/{id}")]
        public async Task<IActionResult> DeleteSamplingRule(int id)
        {
            var rule = await _context.QualitySamplingRules.AsTracking().FirstOrDefaultAsync(r => r.Id == id);
            if (rule == null) return NotFound(new { success = false, message = "规则不存在" });

            _context.QualitySamplingRules.Remove(rule);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "抽检规则删除成功" });
        }

        // ==================== 批次管理 ====================

        [HttpGet("batches")]
        public async Task<IActionResult> GetBatches(string? productCode = null, string? status = null, int page = 1, int pageSize = 100)
        {
            var query = _context.QualityBatches.AsNoTracking();
            if (!string.IsNullOrEmpty(productCode))
                query = query.Where(b => b.ProductCode == productCode);
            if (!string.IsNullOrEmpty(status))
                query = query.Where(b => b.Status == status);

            var totalCount = await query.CountAsync();
            var items = await query.OrderByDescending(b => b.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var batchIds = items.Select(b => b.Id).ToList();
            var tasks = await _context.QualityTasks
                .Where(t => batchIds.Contains(t.BatchId))
                .ToListAsync();

            var batchProductCodes = items.Select(b => b.ProductCode).Distinct().ToList();
            var stations = await _context.QualityProcessStations
                .Where(s => batchProductCodes.Contains(s.ProductCode))
                .ToListAsync();

            var engTypeIds = stations.Select(s => s.EngineeringTypeId).Distinct().Where(id => id > 0).ToList();
            var engTypes = await _context.QualityEngineeringTypes
                .Where(et => engTypeIds.Contains(et.Id))
                .ToListAsync();

            // 加载所有抽检规则
            var rules = await _context.QualitySamplingRules
                .Where(r => batchProductCodes.Contains(r.ProductCode))
                .ToDictionaryAsync(r => r.ProductCode, r => r);

            // 为每个批次计算其在同产品中的序号（按创建时间排序）
            var allBatchesForProducts = await _context.QualityBatches
                .Where(b => batchProductCodes.Contains(b.ProductCode))
                .OrderBy(b => b.CreatedAt)
                .ToListAsync();
            var batchIndexMap = new Dictionary<int, int>();
            var productCounters = new Dictionary<string, int>();
            foreach (var ab in allBatchesForProducts)
            {
                productCounters.TryGetValue(ab.ProductCode, out int cnt);
                cnt++;
                productCounters[ab.ProductCode] = cnt;
                batchIndexMap[ab.Id] = cnt;
            }

            var result = items.Select(b =>
            {
                var batchTasks = tasks.Where(t => t.BatchId == b.Id).ToList();
                var batchStations = stations.Where(s => s.ProductCode == b.ProductCode).ToList();
                var rule = rules.GetValueOrDefault(b.ProductCode);

                // 根据抽检规则计算每个工程类型预期任务数
                int expectedPerStation = 1;
                if (rule != null)
                {
                    if (rule.TriggerType == "按产量" && rule.TriggerValue > 0)
                        expectedPerStation = Math.Max(1, b.Quantity / rule.TriggerValue);
                    else if (rule.TriggerType == "按批次" && rule.TriggerValue > 0)
                    {
                        var batchIndex = batchIndexMap.GetValueOrDefault(b.Id, 1);
                        expectedPerStation = batchIndex % rule.TriggerValue == 0 ? 1 : 0;
                    }
                    else if (rule.TriggerType == "按时间")
                        expectedPerStation = 1; // 按时间触发：每个工序预期 1 个任务
                }

                // 按工程类型分组
                var engProgress = new List<object>();
                var engGroups = batchStations
                    .GroupBy(s => s.EngineeringTypeId > 0 ? s.EngineeringTypeId : 0)
                    .OrderBy(g =>
                    {
                        var key = g.Key;
                        var et = engTypes.FirstOrDefault(e => e.Id == key);
                        return et != null ? et.SortOrder : 999;
                    });

                foreach (var g in engGroups)
                {
                    var engTypeId = g.Key;
                    var engTypeName = engTypeId > 0 ? (engTypes.FirstOrDefault(e => e.Id == engTypeId)?.TypeName ?? "未分类") : "未分类";
                    var stationIds = g.Select(s => s.Id).ToList();
                    var stationCount = g.Count();
                    var totalExpected = stationCount * expectedPerStation;
                    var completedTasks = batchTasks
                        .Where(t => t.Status == "已完成" && stationIds.Contains(t.StationId))
                        .Count();
                    string display;
                    if (totalExpected == 0)
                        display = "未触发";
                    else if (rule?.TriggerType == "按时间")
                    {
                        // 按时间触发：基于任务完成情况显示
                        var totalTasks = batchTasks
                            .Where(t => stationIds.Contains(t.StationId))
                            .Count();
                        if (totalTasks == 0)
                            display = "待触发";
                        else if (completedTasks >= totalTasks)
                            display = "已检";
                        else
                            display = $"{completedTasks}/{totalTasks}";
                    }
                    else if (completedTasks >= totalExpected)
                        display = "已检";
                    else
                        display = $"{completedTasks}/{totalExpected}";
                    engProgress.Add(new { engineeringType = engTypeName, display });
                }

                return new
                {
                    id = b.Id,
                    batchCode = b.BatchCode,
                    productCode = b.ProductCode,
                    productionLine = b.ProductionLine,
                    quantity = b.Quantity,
                    status = b.Status,
                    createdAt = b.CreatedAt,
                    engineeringProgress = engProgress
                };
            }).ToList();

            return Ok(new { Items = result, Page = page, PageSize = pageSize, TotalCount = totalCount });
        }

        [HttpPost("batches")]
        public async Task<IActionResult> CreateBatch([FromBody] CreateBatchRequest request)
        {
            var now = DateTime.UtcNow;
            var datePrefix = now.ToString("yyyyMMdd");
            var todayBatches = await _context.QualityBatches
                .Where(b => b.BatchCode.StartsWith($"QC{datePrefix}"))
                .OrderByDescending(b => b.BatchCode)
                .FirstOrDefaultAsync();

            int seq;
            if (todayBatches != null)
            {
                var lastSeq = todayBatches.BatchCode.Replace($"QC{datePrefix}", "");
                int.TryParse(lastSeq, out seq);
                seq++;
            }
            else
                seq = 1;

            var batchCode = $"QC{datePrefix}{seq:D3}";

            var batch = new QualityBatch
            {
                BatchCode = batchCode,
                ProductCode = request.ProductCode,
                ProductionLine = request.ProductionLine,
                Quantity = request.Quantity,
                Status = "待检"
            };
            _context.QualityBatches.Add(batch);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, id = batch.Id, message = "批次注册成功" });
        }

        [HttpPut("batches/{id}")]
        public async Task<IActionResult> UpdateBatch(int id, [FromBody] UpdateBatchRequest request)
        {
            var batch = await _context.QualityBatches.AsTracking().FirstOrDefaultAsync(b => b.Id == id);
            if (batch == null) return NotFound(new { success = false, message = "批次不存在" });

            if (!string.IsNullOrEmpty(request.ProductCode)) batch.ProductCode = request.ProductCode;
            if (!string.IsNullOrEmpty(request.ProductionLine)) batch.ProductionLine = request.ProductionLine;
            if (request.Quantity.HasValue) batch.Quantity = request.Quantity.Value;
            if (!string.IsNullOrEmpty(request.Status)) batch.Status = request.Status;

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "批次更新成功" });
        }

        [HttpDelete("batches/{id}")]
        public async Task<IActionResult> DeleteBatch(int id)
        {
            var batch = await _context.QualityBatches.AsTracking().FirstOrDefaultAsync(b => b.Id == id);
            if (batch == null) return NotFound(new { success = false, message = "批次不存在" });

            // 数据库级联 ON DELETE CASCADE 自动清理关联数据
            _context.QualityBatches.Remove(batch);
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = "批次及其关联的任务、结果、照片、异常、处置记录已全部删除" });
        }

        // ==================== 模板查询（组合接口） ====================

        [HttpGet("template/{productCode}")]
        public async Task<IActionResult> GetFullTemplate(string productCode)
        {
            var stations = await _context.QualityProcessStations
                .Where(s => s.ProductCode == productCode)
                .OrderBy(s => s.StationOrder)
                .ToListAsync();

            if (stations.Count == 0)
                return Ok(new { productCode, stations = new List<object>(), checkItems = new List<object>(), samplingRules = new List<object>() });

            var stationIds = stations.Select(s => s.Id).ToList();
            var checkItems = await _context.QualityCheckItems
                .Where(i => stationIds.Contains(i.StationId))
                .OrderBy(i => i.SortOrder)
                .ToListAsync();

            var samplingRules = await _context.QualitySamplingRules
                .Where(r => r.ProductCode == productCode)
                .ToListAsync();

            var result = stations.Select(s => new
            {
                station = s,
                checkItems = checkItems.Where(i => i.StationId == s.Id).ToList()
            }).ToList();

            return Ok(new
            {
                productCode,
                stations = result,
                samplingRules
            });
        }

        // ==================== 任务引擎 ====================

        [HttpPost("tasks/generate")]
        public async Task<IActionResult> GenerateTasks([FromBody] GenerateTasksRequest request)
        {
            var batch = await _context.QualityBatches.AsTracking().FirstOrDefaultAsync(b => b.Id == request.BatchId);
            if (batch == null) return NotFound(new { success = false, message = "批次不存在" });

            if (batch.Status == "已通过" || batch.Status == "已处置")
                return BadRequest(new { success = false, message = "该批次已关闭，无法生成任务" });

            batch.Status = "检验中";
            var (generated, _) = await RegenerateTasksForBatch(batch, request.AssignedTo, clearPending: false);
            await _context.SaveChangesAsync();

            return Ok(new { success = true, generated, message = $"生成 {generated} 个巡检任务" });
        }

        /// <summary>为批次生成/更新巡检任务。clearPending=true 时先删除待执行任务再重建。</summary>
        private async Task<(int generated, int cleared)> RegenerateTasksForBatch(QualityBatch batch, string? defaultAssignedTo, bool clearPending)
        {
            var now = DateTime.UtcNow;
            var productCode = batch.ProductCode;
            int cleared = 0;

            // 删除待执行任务（规则变更时清理旧任务）
            if (clearPending)
            {
                var pendingTasks = await _context.QualityTasks.AsTracking()
                    .Where(t => t.BatchId == batch.Id && t.Status == "待执行")
                    .ToListAsync();
                cleared = pendingTasks.Count;
                if (cleared > 0)
                {
                    _context.QualityTasks.RemoveRange(pendingTasks);
                    await _context.SaveChangesAsync(); // 先提交删除，后续 AnyAsync 才能看到最新状态
                }
            }

            var stations = await _context.QualityProcessStations
                .Where(s => s.ProductCode == productCode)
                .OrderBy(s => s.StationOrder)
                .ToListAsync();

            if (stations.Count == 0)
                return (0, cleared);

            var batchIndex = await _context.QualityBatches
                .Where(b => b.ProductCode == productCode)
                .CountAsync();

            var rule = await _context.QualitySamplingRules
                .FirstOrDefaultAsync(r => r.ProductCode == productCode);

            int taskCountPerStation = 1;
            bool isTimeTrigger = false;
            if (rule != null)
            {
                if (rule.TriggerType == "按产量")
                    taskCountPerStation = Math.Max(1, batch.Quantity / rule.TriggerValue);
                else if (rule.TriggerType == "按批次")
                    taskCountPerStation = batchIndex % rule.TriggerValue == 0 ? 1 : 0;
                else if (rule.TriggerType == "按时间")
                { isTimeTrigger = true; taskCountPerStation = 1; }
            }

            var stationIds = stations.Select(s => s.Id).ToList();
            var allStationInspectors = await _context.QualityStationInspectors
                .Where(si => stationIds.Contains(si.StationId))
                .ToListAsync();

            var generated = 0;
            foreach (var station in stations)
            {
                if (isTimeTrigger && rule != null)
                {
                    var lastTrigger = await _context.QualityTasks
                        .Where(t => t.StationId == station.Id && t.Status == "已完成")
                        .OrderByDescending(t => t.CompleteTime)
                        .Select(t => t.CompleteTime)
                        .FirstOrDefaultAsync();
                    if (lastTrigger.HasValue && (now - lastTrigger.Value).TotalMinutes < rule.TriggerValue)
                        continue;
                }

                for (int i = 1; i <= taskCountPerStation; i++)
                {
                    var existing = await _context.QualityTasks.AnyAsync(t =>
                        t.BatchId == batch.Id && t.StationId == station.Id && t.TaskType == "常规" && t.SamplingIndex == i);
                    if (!existing)
                    {
                        var stationInspectors = allStationInspectors.Where(si => si.StationId == station.Id).ToList();
                        var assignedTo = stationInspectors.Count > 0 ? stationInspectors.First().EmployeeId
                            : (!string.IsNullOrEmpty(defaultAssignedTo) ? defaultAssignedTo.ToUpperInvariant() : "WEB");

                        _context.QualityTasks.Add(new QualityTask
                        {
                            BatchId = batch.Id, StationId = station.Id, TaskType = "常规",
                            AssignedTo = assignedTo, Status = "待执行",
                            TriggerTime = now, SamplingIndex = i
                        });
                        generated++;
                    }
                }
            }

            return (generated, cleared);
        }

        [HttpGet("tasks")]
        public async Task<IActionResult> GetTasks(int? batchId = null, string? status = null, string? taskType = null, int page = 1, int pageSize = 100)
        {
            IQueryable<QualityTask> query = _context.QualityTasks
                .AsNoTracking()
                .Include(t => t.Batch)
                .Include(t => t.Station);

            if (batchId.HasValue)
                query = query.Where(t => t.BatchId == batchId.Value);
            if (!string.IsNullOrEmpty(status))
                query = query.Where(t => t.Status == status);
            if (!string.IsNullOrEmpty(taskType))
                query = query.Where(t => t.TaskType == taskType);

            var totalCount = await query.CountAsync();
            var items = await query.OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return Ok(new { Items = items, Page = page, PageSize = pageSize, TotalCount = totalCount });
        }

        [HttpGet("tasks/pending")]
        public async Task<IActionResult> GetPendingTasks(string employeeId)
        {
            var normalizedId = employeeId.ToUpperInvariant();
            var tasks = await _context.QualityTasks
                .AsNoTracking()
                .Include(t => t.Batch)
                .Include(t => t.Station)
                .Where(t => t.AssignedTo == normalizedId && t.Status == "待执行")
                .OrderByDescending(t => t.TriggerTime)
                .ToListAsync();

            return Ok(tasks);
        }

        [HttpGet("tasks/{id}")]
        public async Task<IActionResult> GetTaskDetail(int id)
        {
            var task = await _context.QualityTasks
                .Include(t => t.Batch)
                .Include(t => t.Station)
                .FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "任务不存在" });

            var checkItems = await _context.QualityCheckItems
                .Where(i => i.StationId == task.StationId)
                .OrderBy(i => i.SortOrder)
                .ToListAsync();

            var existingResults = await _context.QualityTaskResults
                .Where(r => r.TaskId == id)
                .ToListAsync();

            return Ok(new
            {
                task,
                checkItems,
                existingResults
            });
        }

        // ==================== 巡检执行 ====================

        [HttpPost("tasks/{id}/start")]
        public async Task<IActionResult> StartTask(int id, [FromBody] StartTaskRequest request)
        {
            var task = await _context.QualityTasks.AsTracking().FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "任务不存在" });

            if (task.Status != "待执行")
                return BadRequest(new { success = false, message = $"任务状态为 {task.Status}，无法开始" });

            var normalizedId = request.EmployeeId.ToUpperInvariant();
            if (task.AssignedTo != normalizedId)
                return BadRequest(new { success = false, message = "该任务未指派给此工号" });

            var isQualified = await _context.QualifiedInspectors
                .AnyAsync(o => o.EmployeeId == normalizedId);
            if (!isQualified)
                return BadRequest(new { success = false, message = "该工号无巡检资格" });

            var batch = await _context.QualityBatches.AsTracking()
                .FirstOrDefaultAsync(b => b.Id == task.BatchId);
            if (batch == null || batch.BatchCode != request.BatchCode)
                return BadRequest(new { success = false, message = "批次码不匹配" });

            task.Status = "执行中";
            task.StartTime = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = "任务已开始" });
        }

        [HttpPost("tasks/{id}/submit")]
        public async Task<IActionResult> SubmitTask(int id, [FromBody] SubmitTaskRequest request)
        {
            var task = await _context.QualityTasks
                .AsTracking()
                .Include(t => t.Batch)
                .Include(t => t.Station)
                .FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "任务不存在" });

            if (task.Status != "执行中")
                return BadRequest(new { success = false, message = $"任务状态为 {task.Status}，无法提交" });

            var checkItems = await _context.QualityCheckItems
                .Where(i => i.StationId == task.StationId)
                .ToListAsync();

            if (checkItems.Count == 0)
                return BadRequest(new { success = false, message = "该工序无检查项" });

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {

            var samplingRule = await _context.QualitySamplingRules
                .FirstOrDefaultAsync(r => r.ProductCode == task.Batch!.ProductCode && r.TriggerType == "按产量");
            var sampleCount = samplingRule?.SampleCount ?? 1;

            var hasAbnormal = false;
            foreach (var item in request.Results)
            {
                var checkItem = checkItems.FirstOrDefault(ci => ci.Id == item.CheckItemId);
                if (checkItem == null)
                    return BadRequest(new { success = false, message = $"检查项 {item.CheckItemId} 不属于该工序" });

                bool isNormal = item.IsNormal;

                if (checkItem.CheckType == "计量" && !string.IsNullOrEmpty(item.ResultValue))
                {
                    if (decimal.TryParse(item.ResultValue, out decimal measuredValue))
                    {
                        if (checkItem.NormalMin.HasValue && measuredValue < checkItem.NormalMin.Value)
                            isNormal = false;
                        if (checkItem.NormalMax.HasValue && measuredValue > checkItem.NormalMax.Value)
                            isNormal = false;
                    }
                }

                if (!isNormal)
                    hasAbnormal = true;

                foreach (var sampleIdx in item.SampleIndices)
                {
                    var result = new QualityTaskResult
                    {
                        TaskId = id,
                        CheckItemId = item.CheckItemId,
                        SampleIndex = sampleIdx,
                        ResultValue = item.ResultValue,
                        IsNormal = isNormal,
                        DefectType = item.DefectType,
                        Remark = item.Remark
                    };
                    _context.QualityTaskResults.Add(result);
                }
            }

            await _context.SaveChangesAsync();

            if (hasAbnormal)
            {
                await CreateAnomalyAsync(task, request.EmployeeId);
            }

            task.Status = "已完成";
            task.CompleteTime = DateTime.UtcNow;

            var allTasks = await _context.QualityTasks
                .Where(t => t.BatchId == task.BatchId && t.TaskType == "常规")
                .ToListAsync();

            var allCompleted = allTasks.All(t => t.Status == "已完成");
            var anyAnomaly = await _context.QualityAnomalies.AnyAsync(a => a.BatchId == task.BatchId && a.Status != "已关闭");

            var batch_ = await _context.QualityBatches.AsTracking().FirstOrDefaultAsync(b => b.Id == task.BatchId);
            if (batch_ != null)
            {
                var currentStatus = batch_.Status;
                if (allCompleted && !anyAnomaly)
                    batch_.Status = "已通过";
                else if (anyAnomaly)
                    batch_.Status = "已冻结";
                else if (currentStatus == "检验中")
                    batch_.Status = "检验中";
            }

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return Ok(new
            {
                success = true,
                message = "提交成功",
                hasAbnormal,
                batchStatus = batch_?.Status
            });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        [HttpPost("tasks/{id}/photos")]
        public async Task<IActionResult> UploadTaskPhotos(int id, IFormFile[] files)
        {
            if (files.Length == 0)
                return BadRequest(new { success = false, message = "请上传文件" });

            var allowedTypes = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };
            var maxSizeBytes = 10 * 1024 * 1024;
            foreach (var file in files)
            {
                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (!allowedTypes.Contains(ext))
                    return BadRequest(new { success = false, message = $"不支持的文件类型: {file.FileName}" });
                if (file.Length > maxSizeBytes)
                    return BadRequest(new { success = false, message = $"文件过大: {file.FileName}（最大 10MB）" });
            }

            var results = await _context.QualityTaskResults
                .Where(r => r.TaskId == id)
                .ToListAsync();

            if (results.Count == 0)
                return BadRequest(new { success = false, message = "任务无检查结果" });

            var resultId = int.Parse(files[0].FileName.Split('_').FirstOrDefault() ?? "0");
            var result = results.FirstOrDefault(r => r.Id == resultId) ?? results.First();

            var webRootPath = _env.WebRootPath;
            var uploadDir = Path.Combine(webRootPath, "quality_photos", id.ToString());
            Directory.CreateDirectory(uploadDir);

            var uploadedPaths = new List<string>();
            foreach (var file in files)
            {
                var fileName = $"{result.Id}_{Guid.NewGuid():N}.jpg";
                var filePath = Path.Combine(uploadDir, fileName);
                using (var stream = new FileStream(filePath, FileMode.Create))
                    await file.CopyToAsync(stream);
                uploadedPaths.Add($"/quality_photos/{id}/{fileName}");
            }

            foreach (var path in uploadedPaths)
            {
                _context.QualityTaskPhotos.Add(new QualityTaskPhoto
                {
                    ResultId = result.Id,
                    PhotoPath = path,
                    UploadedBy = "system"
                });
            }

            await _context.SaveChangesAsync();
            return Ok(new { success = true, paths = uploadedPaths, message = $"上传 {uploadedPaths.Count} 张照片成功" });
        }

        // ==================== 异常自动创建 ====================

        private async Task CreateAnomalyAsync(QualityTask task, string createdBy)
        {
            var abnormalResults = await _context.QualityTaskResults
                .Where(r => r.TaskId == task.Id && !r.IsNormal)
                .ToListAsync();

            if (abnormalResults.Count == 0) return;

            var resultIds = abnormalResults.Select(r => r.Id).ToList();
            var photos = await _context.QualityTaskPhotos
                .Where(p => resultIds.Contains(p.ResultId))
                .Select(p => p.PhotoPath)
                .ToListAsync();

            var defectTypes = abnormalResults.Select(r => r.DefectType).Where(d => !string.IsNullOrEmpty(d)).Distinct().ToList();
            var severity = DetermineSeverity(defectTypes);
            DateTime? deadline = severity switch
            {
                "严重" => DateTime.UtcNow.AddMinutes(30),
                "一般" => DateTime.UtcNow.AddHours(1),
                _ => DateTime.UtcNow.AddHours(2)
            };

            var anomaly = new QualityAnomaly
            {
                TaskId = task.Id,
                BatchId = task.BatchId,
                Severity = severity,
                DefectDescription = string.Join("；", defectTypes),
                DefectPhotosJson = photos.Count > 0 ? System.Text.Json.JsonSerializer.Serialize(photos) : null,
                DisposalSuggestion = "待确认",
                Status = "待处理",
                SeverityDeadline = deadline,
                CreatedBy = createdBy.ToUpperInvariant()
            };
            _context.QualityAnomalies.Add(anomaly);

            var freezeBatch = await _context.QualityBatches.AsTracking()
                .FirstOrDefaultAsync(b => b.Id == task.BatchId);
            if (freezeBatch != null)
                freezeBatch.Status = "已冻结";
            await _context.SaveChangesAsync();
        }

        // ==================== 异常管理 ====================

        [HttpGet("anomalies")]
        public async Task<IActionResult> GetAnomalies(string? status = null, int? batchId = null, int page = 1, int pageSize = 100)
        {
            var query = _context.QualityAnomalies.AsNoTracking();
            if (!string.IsNullOrEmpty(status))
                query = query.Where(a => a.Status == status);
            if (batchId.HasValue)
                query = query.Where(a => a.BatchId == batchId.Value);

            var totalCount = await query.CountAsync();
            var items = await query.OrderByDescending(a => a.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var ids = items.Select(a => a.Id).ToList();
            var disposals = await _context.QualityDisposals
                .Where(d => ids.Contains(d.AnomalyId))
                .ToListAsync();

            var result = items.Select(a => new
            {
                anomaly = a,
                disposals = disposals.Where(d => d.AnomalyId == a.Id).ToList(),
                isOverdue = a.SeverityDeadline.HasValue && a.SeverityDeadline.Value < DateTime.UtcNow && a.Status != "已关闭"
            }).ToList();

            return Ok(new { Items = result, Page = page, PageSize = pageSize, TotalCount = totalCount });
        }

        [HttpGet("anomalies/{id}")]
        public async Task<IActionResult> GetAnomalyDetail(int id)
        {
            var anomaly = await _context.QualityAnomalies
                .AsNoTracking()
                .Include(a => a.Disposals)
                .FirstOrDefaultAsync(a => a.Id == id);
            if (anomaly == null) return NotFound(new { success = false, message = "异常单不存在" });

            var task = await _context.QualityTasks
                .AsNoTracking()
                .Include(t => t.Batch)
                .Include(t => t.Station)
                .FirstOrDefaultAsync(t => t.Id == anomaly.TaskId);

            var abnormalResults = await _context.QualityTaskResults
                .Where(r => r.TaskId == anomaly.TaskId && !r.IsNormal)
                .ToListAsync();

            var isOverdue = anomaly.SeverityDeadline.HasValue && anomaly.SeverityDeadline.Value < DateTime.UtcNow && anomaly.Status != "已关闭";

            return Ok(new
            {
                anomaly,
                task,
                abnormalResults,
                isOverdue
            });
        }

        [HttpGet("anomalies/overdue")]
        public async Task<IActionResult> GetOverdueAnomalies()
        {
            var now = DateTime.UtcNow;
            var overdue = await _context.QualityAnomalies
                .AsNoTracking()
                .Where(a => a.SeverityDeadline.HasValue && a.SeverityDeadline.Value < now && a.Status != "已关闭")
                .OrderBy(a => a.SeverityDeadline)
                .ToListAsync();
            return Ok(overdue);
        }

        [HttpPost("anomalies/{id}/assign")]
        public async Task<IActionResult> AssignAnomaly(int id, [FromBody] AssignAnomalyRequest request)
        {
            var anomaly = await _context.QualityAnomalies.AsTracking().FirstOrDefaultAsync(a => a.Id == id);
            if (anomaly == null) return NotFound(new { success = false, message = "异常单不存在" });
            if (anomaly.Status != "待处理") return BadRequest(new { success = false, message = $"状态为 {anomaly.Status}，无法指派" });

            anomaly.Status = "处置中";
            anomaly.DisposalSuggestion = request.DisposalAction ?? anomaly.DisposalSuggestion;

            var disposal = new QualityDisposal
            {
                AnomalyId = id,
                AssignedTo = request.AssignedTo,
                DisposalAction = request.DisposalAction ?? ""
            };
            _context.QualityDisposals.Add(disposal);
            await _context.SaveChangesAsync();

            return Ok(new { success = true, disposalId = disposal.Id, message = "已指派" });
        }

        [HttpPost("disposals")]
        public async Task<IActionResult> SubmitDisposal([FromBody] SubmitDisposalRequest request)
        {
            var disposal = await _context.QualityDisposals.AsTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DisposalId);
            if (disposal == null) return NotFound(new { success = false, message = "处置记录不存在" });

            disposal.RootCause = request.RootCause;
            disposal.DisposalResult = request.DisposalResult;
            disposal.CompletedBy = request.CompletedBy.ToUpperInvariant();
            disposal.CompletedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            var anomaly = await _context.QualityAnomalies.AsTracking()
                .FirstOrDefaultAsync(a => a.Id == disposal.AnomalyId);
            if (anomaly != null)
            {
                anomaly.Status = "待复检";

                var originalTask = await _context.QualityTasks
                    .Include(t => t.Station)
                    .FirstOrDefaultAsync(t => t.Id == anomaly.TaskId);
                var reTask = new QualityTask
                {
                    BatchId = anomaly.BatchId,
                    StationId = originalTask?.StationId ?? 0,
                    TaskType = "复检",
                    AssignedTo = anomaly.CreatedBy,
                    Status = "待执行",
                    TriggerTime = DateTime.UtcNow
                };
                _context.QualityTasks.Add(reTask);
            }

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "处置完成，已生成复检任务" });
        }

        // ==================== 统计报表 ====================

        [HttpGet("stats/completion-rate")]
        public async Task<IActionResult> GetCompletionRate(int year, int month)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1).AddTicks(-1);

            var totalTasks = await _context.QualityTasks.CountAsync(t => t.CreatedAt >= start && t.CreatedAt <= end);
            var completedTasks = await _context.QualityTasks.CountAsync(t =>
                t.CreatedAt >= start && t.CreatedAt <= end && t.Status == "已完成");
            var overdueTasks = await _context.QualityTasks.CountAsync(t =>
                t.CreatedAt >= start && t.CreatedAt <= end && t.Status == "已超时");

            return Ok(new
            {
                year, month, totalTasks, completedTasks, overdueTasks,
                completionRate = totalTasks > 0 ? Math.Round((double)completedTasks / totalTasks * 100, 1) : 0
            });
        }

        [HttpGet("stats/defect-trend")]
        public async Task<IActionResult> GetDefectTrend(int year, int month)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1).AddTicks(-1);

            var anomalies = await _context.QualityAnomalies
                .Where(a => a.CreatedAt >= start && a.CreatedAt <= end)
                .ToListAsync();

            var dailyCounts = new Dictionary<string, int>();
            foreach (var a in anomalies)
            {
                var dayKey = a.CreatedAt.ToString("yyyy-MM-dd");
                dailyCounts[dayKey] = dailyCounts.GetValueOrDefault(dayKey) + 1;
            }

            var severityCounts = new
            {
                轻微 = anomalies.Count(a => a.Severity == "轻微"),
                一般 = anomalies.Count(a => a.Severity == "一般"),
                严重 = anomalies.Count(a => a.Severity == "严重")
            };

            var defectTypeCounts = anomalies
                .Where(a => !string.IsNullOrEmpty(a.DefectDescription))
                .Select(a => a.DefectDescription)
                .GroupBy(d => d)
                .OrderByDescending(g => g.Count())
                .Select(g => new { Defect = g.Key, Count = g.Count() })
                .ToList();

            return Ok(new
            {
                year, month,
                dailyCounts = dailyCounts.OrderBy(k => k.Key).ToList(),
                severityCounts,
                defectTypeCounts
            });
        }

        [HttpGet("stats/response-time")]
        public async Task<IActionResult> GetResponseTime(int year, int month)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1).AddTicks(-1);

            var anomalyIds = await _context.QualityAnomalies
                .Where(a => a.CreatedAt >= start && a.CreatedAt <= end && a.Status == "已关闭")
                .Select(a => a.Id)
                .ToListAsync();

            var avgResponseMinutes = 0.0;
            var avgDisposalMinutes = 0.0;
            var avgReinspectMinutes = 0.0;

            if (anomalyIds.Count > 0)
            {
                var disposals = await _context.QualityDisposals
                    .Where(d => anomalyIds.Contains(d.AnomalyId) && d.CompletedAt.HasValue)
                    .ToListAsync();

                var responseTimes = new List<double>();
                foreach (var d in disposals)
                {
                    var anomaly = await _context.QualityAnomalies.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == d.AnomalyId);
                    if (anomaly != null)
                    {
                        var diff = (d.CreatedAt - anomaly.CreatedAt).TotalMinutes;
                        if (diff > 0) responseTimes.Add(diff);
                    }
                }
                if (responseTimes.Count > 0)
                    avgResponseMinutes = Math.Round(responseTimes.Average(), 1);

                var disposalTimes = disposals
                    .Where(d => d.CompletedAt.HasValue && d.CompletedAt.Value >= start && d.CompletedAt.Value <= end)
                    .Select(d => (d.CompletedAt.Value - d.CreatedAt).TotalMinutes)
                    .Where(t => t > 0)
                    .ToList();

                if (disposalTimes.Count > 0)
                    avgDisposalMinutes = Math.Round(disposalTimes.Average(), 1);
            }

            var reinspectTasks = await _context.QualityTasks
                .AsNoTracking()
                .Where(t => t.TaskType == "复检" && t.CreatedAt >= start && t.CreatedAt <= end && t.CompleteTime.HasValue && t.TriggerTime.HasValue)
                .ToListAsync();

            if (reinspectTasks.Count > 0)
            {
                var reinspectTimes = reinspectTasks
                    .Select(t => (t.CompleteTime!.Value - t.TriggerTime!.Value).TotalMinutes)
                    .Where(t => t > 0)
                    .ToList();

                if (reinspectTimes.Count > 0)
                    avgReinspectMinutes = Math.Round(reinspectTimes.Average(), 1);
            }

            return Ok(new
            {
                year, month,
                totalClosed = anomalyIds.Count,
                avgResponseMinutes,
                avgDisposalMinutes,
                avgReinspectMinutes
            });
        }

        [HttpGet("stats/missing-inspection")]
        public async Task<IActionResult> GetMissingInspectionRanking(int year, int month)
        {
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1).AddTicks(-1);

            var pendingBatches = await _context.QualityBatches
                .Where(b => b.CreatedAt >= start && b.CreatedAt <= end && b.Status == "待检")
                .GroupBy(b => b.ProductCode)
                .OrderByDescending(g => g.Count())
                .Select(g => new
                {
                    ProductCode = g.Key,
                    Count = g.Count()
                })
                .ToListAsync();

            return Ok(new { year, month, pendingBatches });
        }

        [HttpGet("stats/dashboard")]
        public async Task<IActionResult> GetDashboard()
        {
            var today = DateTime.Today;
            var monthStart = new DateTime(today.Year, today.Month, 1);

            var todayPending = await _context.QualityTasks.CountAsync(t =>
                t.TriggerTime >= today && t.TriggerTime < today.AddDays(1) && t.Status == "待执行");

            var todayOverdue = await _context.QualityTasks.CountAsync(t =>
                t.TriggerTime < today && t.Status == "待执行");

            var monthAnomalies = await _context.QualityAnomalies.CountAsync(a =>
                a.CreatedAt >= monthStart && a.Status != "已关闭");

            var severeAnomalies = await _context.QualityAnomalies.CountAsync(a =>
                a.CreatedAt >= monthStart && a.Severity == "严重" && a.Status != "已关闭");

            var frozenBatches = await _context.QualityBatches.CountAsync(b => b.Status == "已冻结");

            return Ok(new
            {
                todayPending,
                todayOverdue,
                monthAnomalies,
                severeAnomalies,
                frozenBatches
            });
        }

        [HttpPost("anomalies/{id}/close")]
        public async Task<IActionResult> CloseAnomaly(int id, [FromBody] CloseAnomalyRequest request)
        {
            var anomaly = await _context.QualityAnomalies.AsTracking().FirstOrDefaultAsync(a => a.Id == id);
            if (anomaly == null) return NotFound(new { success = false, message = "异常单不存在" });
            if (anomaly.Status != "待复检" && anomaly.Status != "处置中")
                return BadRequest(new { success = false, message = $"状态为 {anomaly.Status}，无法关闭" });

            anomaly.Status = "已关闭";

            var batch_ = await _context.QualityBatches.AsTracking()
                .FirstOrDefaultAsync(b => b.Id == anomaly.BatchId);
            if (batch_ != null)
            {
                var anyOpen = await _context.QualityAnomalies.AnyAsync(a => a.BatchId == anomaly.BatchId && a.Status != "已关闭");
                if (!anyOpen)
                    batch_.Status = "已通过";
            }

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = "异常单已关闭" });
        }

        private string DetermineSeverity(List<string?> defectTypes)
        {
            var severeKeywords = new[] { "功能失效", "安全隐患", "断裂", "短路" };
            var generalKeywords = new[] { "外观不良", "色差", "划痕", "毛刺" };

            foreach (var defect in defectTypes)
            {
                if (defect == null) continue;
                foreach (var kw in severeKeywords)
                    if (defect.Contains(kw)) return "严重";
            }
            foreach (var defect in defectTypes)
            {
                if (defect == null) continue;
                foreach (var kw in generalKeywords)
                    if (defect.Contains(kw)) return "一般";
            }
            return "轻微";
        }

        // ==================== 请求 DTOs ====================

        public class CreateProductRequest { [System.ComponentModel.DataAnnotations.Required] public string? ProductCode { get; set; } public string? ProductName { get; set; } }
        public class UpdateProductRequest { [System.ComponentModel.DataAnnotations.Required] public string? ProductCode { get; set; } public string? ProductName { get; set; } }
        public class CreateStationRequest { [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string ProductCode { get; set; } = ""; [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string StationName { get; set; } = ""; public int StationOrder { get; set; } public int EngineeringTypeId { get; set; } public bool RequirePhoto { get; set; } }
        public class UpdateStationRequest { public string? ProductCode { get; set; } public string? StationName { get; set; } public int? StationOrder { get; set; } public int EngineeringTypeId { get; set; } public bool RequirePhoto { get; set; } }
        public class CreateCheckItemRequest
        {
            public int StationId { get; set; }
            public string ItemName { get; set; } = "";
            public string? ItemCategory { get; set; }
            public string? CheckType { get; set; }
            public string? Unit { get; set; }
            public decimal? NormalMin { get; set; }
            public decimal? NormalMax { get; set; }
            public bool RequirePhoto { get; set; }
            public int SortOrder { get; set; }
            public string? ExpectedDetections { get; set; }
        }
        public class BatchCreateCheckItemsRequest
        {
            public int StationId { get; set; }
            public List<CreateCheckItemRequest> Items { get; set; } = new();
        }
        public class UpdateCheckItemRequest
        {
            public string? ItemName { get; set; }
            public string? ItemCategory { get; set; }
            public string? CheckType { get; set; }
            public string? Unit { get; set; }
            public decimal? NormalMin { get; set; }
            public decimal? NormalMax { get; set; }
            public bool? RequirePhoto { get; set; }
            public int? SortOrder { get; set; }
            public string? ExpectedDetections { get; set; }
        }
        public class CreateSamplingRuleRequest { public string ProductCode { get; set; } = ""; public string? TriggerType { get; set; } public int TriggerValue { get; set; } public int SampleCount { get; set; } = 1; }
        public class UpdateSamplingRuleRequest { public string? ProductCode { get; set; } public string? TriggerType { get; set; } public int? TriggerValue { get; set; } public int? SampleCount { get; set; } }
        public class CreateBatchRequest { [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string ProductCode { get; set; } = ""; public string? ProductionLine { get; set; } public int Quantity { get; set; } }
        public class UpdateBatchRequest { public string? ProductCode { get; set; } public string? ProductionLine { get; set; } public int? Quantity { get; set; } public string? Status { get; set; } }
        public class CreateEngineeringTypeRequest { [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string TypeName { get; set; } = ""; public int InspectionFrequency { get; set; } = 1; }
        public class AddStationInspectorRequest { public int StationId { get; set; } [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string EmployeeId { get; set; } = ""; }
        public class GenerateTasksRequest { [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)] public int BatchId { get; set; } public string? AssignedTo { get; set; } }
        public class StartTaskRequest { [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string EmployeeId { get; set; } = ""; [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1)] public string BatchCode { get; set; } = ""; }
        public class SubmitTaskRequest
        {
            public string EmployeeId { get; set; } = "";
            public List<SubmitResultItem> Results { get; set; } = new();
        }
        public class SubmitResultItem
        {
            public int CheckItemId { get; set; }
            public string? ResultValue { get; set; }
            public bool IsNormal { get; set; }
            public string? DefectType { get; set; }
            public string? Remark { get; set; }
            public List<int> SampleIndices { get; set; } = new() { 1 };
        }
        public class AssignAnomalyRequest { public string AssignedTo { get; set; } = ""; public string? DisposalAction { get; set; } }
        public class SubmitDisposalRequest { public int DisposalId { get; set; } public string? RootCause { get; set; } public string? DisposalResult { get; set; } public string CompletedBy { get; set; } = ""; }
        public class CloseAnomalyRequest { public string Note { get; set; } = ""; }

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

        /// <summary>
        /// 缩放图片至最大宽度，保持宽高比（复制自 InspectionController）
        /// </summary>
        private static SKBitmap ResizeToMaxWidth(SKBitmap original, int maxWidth)
        {
            if (original.Width <= maxWidth)
                return original.Copy();

            float ratio = (float)maxWidth / original.Width;
            int newHeight = (int)(original.Height * ratio);
            var resized = original.Resize(new SKImageInfo(maxWidth, newHeight), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            return resized ?? original.Copy();
        }

        /// <summary>
        /// 居中裁切至目标尺寸（复制自 InspectionController）
        /// </summary>
        private static SKBitmap CropCenter(SKBitmap source, int width, int height)
        {
            int cropX = Math.Max(0, (source.Width - width) / 2);
            int cropY = Math.Max(0, (source.Height - height) / 2);
            int cropW = Math.Min(width, source.Width);
            int cropH = Math.Min(height, source.Height);

            var rect = new SKRectI(cropX, cropY, cropX + cropW, cropY + cropH);
            var cropped = new SKBitmap(cropW, cropH);
            source.ExtractSubset(cropped, rect);

            // 如果裁切后小于目标尺寸，创建目标尺寸的画布居中放置
            if (cropW == width && cropH == height)
                return cropped;

            var canvas = new SKBitmap(width, height);
            using var g = new SKCanvas(canvas);
            g.Clear(SKColors.Black);
            g.DrawBitmap(cropped, (width - cropW) / 2, (height - cropH) / 2);
            cropped.Dispose();
            return canvas;
        }

        // ===== 品质巡检种子数据：全部写入 quality_* 新表 =====
        [HttpPost("seed")]
        public IActionResult SeedData()
        {
            var now = DateTime.UtcNow;

            // 清空所有 quality_* 表（FK 从子到父）
            _context.QualityDisposals.ExecuteDelete();
            _context.QualityAnomalies.ExecuteDelete();
            _context.QualityTaskPhotos.ExecuteDelete();
            _context.QualityTaskResults.ExecuteDelete();
            _context.QualityTasks.ExecuteDelete();
            _context.QualityBatches.ExecuteDelete();
            _context.QualitySamplingRules.ExecuteDelete();
            _context.QualityCheckItems.ExecuteDelete();
            _context.QualityStationInspectors.ExecuteDelete();
            _context.QualityProcessStations.ExecuteDelete();
            _context.QualityEngineeringTypes.ExecuteDelete();
            _context.QualityProducts.ExecuteDelete();

            // 工程类型（inspectionFrequency: 1=每批必检, N=每N批抽检一次）
            _context.QualityEngineeringTypes.AddRange(
                new QualityEngineeringType { TypeName = "实装", SortOrder = 1, InspectionFrequency = 1 },
                new QualityEngineeringType { TypeName = "DIP", SortOrder = 2, InspectionFrequency = 1 },
                new QualityEngineeringType { TypeName = "检测", SortOrder = 3, InspectionFrequency = 5 }
            );
            _context.SaveChanges();

            // 按 sortOrder 建立工程类型 ID 映射（sortOrder→id）
            var engIdMap = _context.QualityEngineeringTypes.OrderBy(t => t.SortOrder).ToDictionary(t => t.SortOrder, t => t.Id);

            // --- 生产线 + 基板定义 ---
            var lines = new[] {
                new { Line = "ALINE", Board = "X2430DS51" },
                new { Line = "BLINE", Board = "X1820DM32" },
                new { Line = "CLINE", Board = "X3250EP72" },
                new { Line = "DLINE", Board = "X2100RS48" },
            };

            // 产品（基板）
            _context.QualityProducts.AddRange(lines.Select(l =>
                new QualityProduct { ProductCode = l.Board, ProductName = $"{l.Line}-{l.Board}基板" }));
            _context.SaveChanges();

            // 工序（每条线：SMT贴片→实装, 回流焊→DIP, AOI检测→检测）
            foreach (var l in lines)
            {
                _context.QualityProcessStations.AddRange(
                    new QualityProcessStation { ProductCode = l.Board, StationName = "SMT贴片", StationOrder = 1, EngineeringTypeId = engIdMap[1] },
                    new QualityProcessStation { ProductCode = l.Board, StationName = "回流焊", StationOrder = 2, EngineeringTypeId = engIdMap[2] },
                    new QualityProcessStation { ProductCode = l.Board, StationName = "AOI检测", StationOrder = 3, EngineeringTypeId = engIdMap[3] }
                );
            }
            _context.SaveChanges();

            // 检查项（每个工序 3-4 项，含 require_photo 和 expected_detections YOLO）
            foreach (var l in lines)
            {
                var stSmt = _context.QualityProcessStations.First(s => s.ProductCode == l.Board && s.StationName == "SMT贴片");
                var stReflow = _context.QualityProcessStations.First(s => s.ProductCode == l.Board && s.StationName == "回流焊");
                var stAoi = _context.QualityProcessStations.First(s => s.ProductCode == l.Board && s.StationName == "AOI检测");

                _context.QualityCheckItems.AddRange(
                    // SMT贴片
                    new QualityCheckItem { StationId = stSmt.Id, ItemName = "钢网清洁度", ItemCategory = "外观", CheckType = "判定", RequirePhoto = false, SortOrder = 1 },
                    new QualityCheckItem { StationId = stSmt.Id, ItemName = "贴片偏移", ItemCategory = "尺寸", CheckType = "数值", Unit = "mm", NormalMin = 0m, NormalMax = 0.15m, RequirePhoto = true, ExpectedDetections = "offset", SortOrder = 2 },
                    new QualityCheckItem { StationId = stSmt.Id, ItemName = "元件极性", ItemCategory = "外观", CheckType = "判定", RequirePhoto = true, ExpectedDetections = "polarity", SortOrder = 3 },
                    new QualityCheckItem { StationId = stSmt.Id, ItemName = "虚焊/假焊", ItemCategory = "外观", CheckType = "判定", RequirePhoto = true, ExpectedDetections = "cold_solder", SortOrder = 4 },
                    // 回流焊
                    new QualityCheckItem { StationId = stReflow.Id, ItemName = "炉温曲线", ItemCategory = "温度", CheckType = "数值", Unit = "℃", NormalMin = 235m, NormalMax = 255m, SortOrder = 1 },
                    new QualityCheckItem { StationId = stReflow.Id, ItemName = "焊点光泽", ItemCategory = "外观", CheckType = "判定", RequirePhoto = true, ExpectedDetections = "solder_shine", SortOrder = 2 },
                    new QualityCheckItem { StationId = stReflow.Id, ItemName = "桥接/短路", ItemCategory = "外观", CheckType = "判定", RequirePhoto = true, ExpectedDetections = "bridge_short", SortOrder = 3 },
                    new QualityCheckItem { StationId = stReflow.Id, ItemName = "焊球", ItemCategory = "外观", CheckType = "判定", SortOrder = 4 },
                    // AOI检测
                    new QualityCheckItem { StationId = stAoi.Id, ItemName = "AOI误报率", ItemCategory = "数据", CheckType = "数值", Unit = "%", NormalMin = 0m, NormalMax = 5m, SortOrder = 1 },
                    new QualityCheckItem { StationId = stAoi.Id, ItemName = "漏检率", ItemCategory = "数据", CheckType = "数值", Unit = "%", NormalMin = 0m, NormalMax = 0.1m, SortOrder = 2 }
                );
            }
            _context.SaveChanges();

            // 抽检规则（按产量：每 trigger_value 抽 1 次；按批次；按时间）
            _context.QualitySamplingRules.AddRange(
                new QualitySamplingRule { ProductCode = lines[0].Board, TriggerType = "按产量", TriggerValue = 100, SampleCount = 1 },
                new QualitySamplingRule { ProductCode = lines[1].Board, TriggerType = "按批次", TriggerValue = 2, SampleCount = 1 },
                new QualitySamplingRule { ProductCode = lines[2].Board, TriggerType = "按产量", TriggerValue = 100, SampleCount = 1 },
                new QualitySamplingRule { ProductCode = lines[3].Board, TriggerType = "按时间", TriggerValue = 60, SampleCount = 1 }
            );
            _context.SaveChanges();

            // 批次（今日多条）
            _context.QualityBatches.AddRange(
                new QualityBatch { BatchCode = $"QC{now:yyyyMMdd}001", ProductCode = lines[0].Board, ProductionLine = lines[0].Line, Quantity = 5000, Status = "已通过" },
                new QualityBatch { BatchCode = $"QC{now:yyyyMMdd}002", ProductCode = lines[1].Board, ProductionLine = lines[1].Line, Quantity = 3000, Status = "检验中" },
                new QualityBatch { BatchCode = $"QC{now:yyyyMMdd}003", ProductCode = lines[2].Board, ProductionLine = lines[2].Line, Quantity = 8000, Status = "待检" },
                new QualityBatch { BatchCode = $"QC{now:yyyyMMdd}004", ProductCode = lines[3].Board, ProductionLine = lines[3].Line, Quantity = 6000, Status = "待检" },
                new QualityBatch { BatchCode = $"QC{now:yyyyMMdd}005", ProductCode = lines[0].Board, ProductionLine = lines[0].Line, Quantity = 4500, Status = "检验中" }
            );
            _context.SaveChanges();

            // 合格巡检员（seed 数据依赖）
            var seedInspectors = new[]
            {
                new QualifiedInspector { EmployeeId = "陈强", LastName = "陈强" },
                new QualifiedInspector { EmployeeId = "王平", LastName = "王平" },
                new QualifiedInspector { EmployeeId = "李敏", LastName = "李敏" },
                new QualifiedInspector { EmployeeId = "赵刚", LastName = "赵刚" },
            };
            foreach (var insp in seedInspectors)
            {
                if (!_context.QualifiedInspectors.Any(qi => qi.EmployeeId == insp.EmployeeId))
                    _context.QualifiedInspectors.Add(insp);
            }
            _context.SaveChanges();

            // 任务
            var b1 = _context.QualityBatches.First(b => b.Status == "已通过");
            var b2 = _context.QualityBatches.First(b => b.Status == "检验中");
            var b3 = _context.QualityBatches.Skip(1).First(b => b.Status == "检验中");
            var b4 = _context.QualityBatches.First(b => b.BatchCode.EndsWith("003"));
            var b5 = _context.QualityBatches.First(b => b.BatchCode.EndsWith("004"));

            var stSmtB1 = _context.QualityProcessStations.First(s => s.ProductCode == b1.ProductCode && s.StationName == "SMT贴片");
            var stReflowB1 = _context.QualityProcessStations.First(s => s.ProductCode == b1.ProductCode && s.StationName == "回流焊");
            var stAoiB1 = _context.QualityProcessStations.First(s => s.ProductCode == b1.ProductCode && s.StationName == "AOI检测");

            _context.QualityTasks.AddRange(
                new QualityTask { BatchId = b1.Id, StationId = stSmtB1.Id, TaskType = "常规", AssignedTo = "陈强", Status = "已完成", StartTime = now.AddDays(-0.5), CompleteTime = now.AddDays(-0.5) },
                new QualityTask { BatchId = b1.Id, StationId = stReflowB1.Id, TaskType = "常规", AssignedTo = "陈强", Status = "已完成", StartTime = now.AddDays(-0.3), CompleteTime = now.AddDays(-0.3) },
                new QualityTask { BatchId = b1.Id, StationId = stAoiB1.Id, TaskType = "常规", AssignedTo = "陈强", Status = "已完成", StartTime = now.AddDays(-0.2), CompleteTime = now.AddDays(-0.2) },
                new QualityTask { BatchId = b2.Id, StationId = _context.QualityProcessStations.First(s => s.ProductCode == b2.ProductCode && s.StationName == "SMT贴片").Id, TaskType = "常规", AssignedTo = "王平", Status = "执行中", StartTime = now.AddHours(-1) },
                new QualityTask { BatchId = b3.Id, StationId = _context.QualityProcessStations.First(s => s.ProductCode == b3.ProductCode && s.StationName == "回流焊").Id, TaskType = "常规", AssignedTo = "李敏", Status = "待执行" },
                new QualityTask { BatchId = b4.Id, StationId = _context.QualityProcessStations.First(s => s.ProductCode == b4.ProductCode && s.StationName == "SMT贴片").Id, TaskType = "常规", AssignedTo = "赵刚", Status = "待执行" },
                new QualityTask { BatchId = b5.Id, StationId = _context.QualityProcessStations.First(s => s.ProductCode == b5.ProductCode && s.StationName == "SMT贴片").Id, TaskType = "常规", AssignedTo = "赵刚", Status = "待执行" }
            );
            _context.SaveChanges();

            // 异常
            var t1 = _context.QualityTasks.First(t => t.BatchId == b1.Id && t.StationId == stSmtB1.Id);
            _context.QualityAnomalies.Add(new QualityAnomaly { TaskId = t1.Id, BatchId = b1.Id, Severity = "轻微", DefectDescription = "回流焊后发现3个焊点光泽不良，已返修", Status = "已关闭", CreatedBy = "陈强", CreatedAt = now.AddDays(-1) });
            _context.SaveChanges();

            // 处置
            var a1 = _context.QualityAnomalies.First();
            _context.QualityDisposals.Add(new QualityDisposal { AnomalyId = a1.Id, AssignedTo = "王平", RootCause = "回流焊炉温偏低", DisposalAction = "调整炉温曲线", DisposalResult = "返修后复检合格", CompletedBy = "王平", CompletedAt = now.AddDays(-0.5) });
            _context.SaveChanges();

            return Ok(new { success = true, message = "品质巡检种子数据已插入", products = lines.Length, checksPerProduct = 10 });
        }
    }
}
