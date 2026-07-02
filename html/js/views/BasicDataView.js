import api from '../api.js';

export default {
    template: `
        <div>
            <el-tabs v-model="activeTab" type="border-card">
                <!-- 工程名称 -->
                <el-tab-pane label="工程名称" name="engTypes">
                    <div style="margin-bottom:12px;display:flex;gap:12px">
                        <el-button type="primary" @click="showEngTypeDialog=true;engTypeForm={id:null,typeName:'',inspectionFrequency:1}">新增</el-button>
                    </div>
                    <el-table :data="engTypes" border stripe>
                        <el-table-column prop="typeName" label="工程名称" />
                        <el-table-column prop="sortOrder" label="排序" width="80" />
                        <el-table-column label="巡检频率" width="200">
                            <template #default="{row}">
                                <span v-if="row.inspectionFrequency===1">每批必检</span>
                                <span v-else>每 {{ row.inspectionFrequency }} 批巡检 1 次</span>
                            </template>
                        </el-table-column>
                        <el-table-column label="关联工序数" width="100" align="center">
                            <template #default="{row}">{{ getStationCount(row.id) }}</template>
                        </el-table-column>
                        <el-table-column label="操作" width="120">
                            <template #default="{row}">
                                <el-button size="small" @click="editEngType(row)">编辑</el-button>
                                <el-button size="small" type="danger" @click="deleteEngType(row)">删除</el-button>
                            </template>
                        </el-table-column>
                    </el-table>
                </el-tab-pane>

                <!-- 产品型号 -->
                <el-tab-pane label="基板型号" name="products">
                    <div style="margin-bottom:12px;display:flex;gap:12px">
                        <el-input v-model="productSearch" placeholder="搜索基板型号" clearable style="width:200px" />
                        <el-button type="primary" @click="showProductDialog=true;productForm={id:null,productCode:'',productName:''}">新增</el-button>
                    </div>
                    <el-table :data="products" border stripe>
                        <el-table-column prop="productCode" label="型号编码" width="140" />
                        <el-table-column prop="productName" label="产品名称" />
                        <el-table-column label="操作" width="150">
                            <template #default="{row}">
                                <el-button size="small" @click="editProduct(row)">编辑</el-button>
                                <el-button size="small" type="danger" @click="deleteProduct(row)">删除</el-button>
                            </template>
                        </el-table-column>
                    </el-table>
                </el-tab-pane>

                <!-- 工序管理 -->
                <el-tab-pane label="工序管理" name="stations">
                    <div style="margin-bottom:12px;display:flex;gap:12px">
                        <el-select v-model="stationProductFilter" placeholder="选择基板" clearable style="width:200px" @change="loadStations">
                            <el-option v-for="p in products" :key="p.id" :label="p.productCode+' '+p.productName" :value="p.productCode" />
                        </el-select>
                        <el-select v-model="stationEngFilter" placeholder="选择工程" clearable style="width:150px" @change="loadStations">
                            <el-option v-for="et in engTypes" :key="et.id" :label="et.typeName" :value="et.id" />
                        </el-select>
                        <el-button type="primary" @click="showStationDialog=true;stationForm={id:null,productCode:'',stationName:'',stationOrder:0,engineeringTypeId:0,inspectorIds:[],requirePhoto:false}">新增</el-button>
                    </div>
                    <el-table :data="stations" border stripe>
                        <el-table-column prop="stationName" label="工序名称" />
                        <el-table-column prop="stationOrder" label="排序" width="60" />
                        <el-table-column prop="productCode" label="基板型号" width="120" />
                        <el-table-column prop="engineeringTypeName" label="工程" width="80">
                            <template #default="{row}"><el-tag v-if="row.engineeringTypeName" size="small">{{ row.engineeringTypeName }}</el-tag><span v-else style="color:#909399">未指定</span></template>
                        </el-table-column>
                        <el-table-column label="需拍照" width="70" align="center">
                            <template #default="{row}"><el-tag :type="row.requirePhoto ? 'warning' : 'info'" size="small">{{ row.requirePhoto ? '是' : '否' }}</el-tag></template>
                        </el-table-column>
                        <el-table-column label="指定巡检员" width="220">
                            <template #default="{row}">
                                <template v-if="row.inspectors && row.inspectors.length">
                                    <el-tag v-for="insp in row.inspectors" :key="insp.employeeId" size="small" style="margin:2px" closable @close="removeInspector(row.id, insp.id)">{{ insp.lastName }}({{ insp.employeeId }})</el-tag>
                                </template>
                                <span v-else style="color:#909399">未指定</span>
                            </template>
                        </el-table-column>
                        <el-table-column label="操作" width="220">
                            <template #default="{row}">
                                <el-button size="small" @click="editStation(row)">编辑</el-button>
                                <el-button size="small" type="success" @click="openAssignInspector(row)">分配巡检员</el-button>
                                <el-button size="small" type="danger" @click="deleteStation(row)">删除</el-button>
                            </template>
                        </el-table-column>
                    </el-table>
                </el-tab-pane>

                <!-- 检查项 -->
                <el-tab-pane label="检查项" name="checkItems">
                    <div style="margin-bottom:12px;display:flex;gap:12px">
                        <el-select v-model="checkItemStationFilter" placeholder="选择工序" clearable style="width:200px" @change="loadCheckItems">
                            <el-option v-for="s in stations" :key="s.id" :label="s.stationName+' ('+s.productCode+')'" :value="s.id" />
                        </el-select>
                        <el-button type="primary" @click="showCheckItemDialog=true;checkItemForm={id:null,stationId:null,itemName:'',itemCategory:'',checkType:'判定',unit:'',normalMin:null,normalMax:null,requirePhoto:false,expectedDetections:'',sortOrder:1}">新增</el-button>
                    </div>
                    <el-table :data="checkItems" border stripe>
                        <el-table-column prop="itemName" label="检查项名称" />
                        <el-table-column prop="itemCategory" label="类别" width="100" />
                        <el-table-column prop="checkType" label="类型" width="70">
                            <template #default="{row}">
                                <span class="status-badge" :class="row.checkType==='计量'?'active':'pending'">{{ row.checkType }}</span>
                            </template>
                        </el-table-column>
                        <el-table-column prop="unit" label="单位" width="60" />
                        <el-table-column label="范围" width="120">
                            <template #default="{row}">{{ row.normalMin!=null ? row.normalMin : '-' }} ~ {{ row.normalMax!=null ? row.normalMax : '-' }}</template>
                        </el-table-column>
                        <el-table-column prop="requirePhoto" label="需拍照" width="70">
                            <template #default="{row}">{{ row.requirePhoto ? '是' : '否' }}</template>
                        </el-table-column>
                        <el-table-column label="参考图" width="100" align="center">
                            <template #default="{row}">
                                <el-button size="small" @click="openRefPhotoDialog(row)">
                                    📷 {{ (row.referencePhotos || []).length }}/3
                                </el-button>
                            </template>
                        </el-table-column>
                        <el-table-column prop="expectedDetections" label="YOLO标签" width="120" />
                        <el-table-column label="操作" width="150">
                            <template #default="{row}">
                                <el-button size="small" @click="editCheckItem(row)">编辑</el-button>
                                <el-button size="small" type="danger" @click="deleteCheckItem(row)">删除</el-button>
                            </template>
                        </el-table-column>
                    </el-table>
                </el-tab-pane>

                <!-- 抽检规则 -->
                <el-tab-pane label="抽检规则" name="rules">
                    <div style="margin-bottom:12px;display:flex;gap:12px">
                        <el-select v-model="ruleProductFilter" placeholder="选择基板" clearable style="width:200px" @change="loadRules">
                            <el-option v-for="p in products" :key="p.id" :label="p.productCode+' '+p.productName" :value="p.productCode" />
                        </el-select>
                        <el-button type="primary" @click="showRuleDialog=true;ruleForm={id:null,productCode:'',triggerType:'按产量',triggerValue:100,sampleCount:1}">新增规则</el-button>
                    </div>
                    <el-table :data="rules" border stripe>
                        <el-table-column prop="productCode" label="基板型号" width="140" />
                        <el-table-column prop="triggerType" label="触发类型" width="80" />
                        <el-table-column prop="triggerValue" label="触发值" width="80" />
                        <el-table-column label="频率说明" width="200">
                            <template #default="{row}">
                                <span v-if="row.triggerType==='按产量'">每 {{ row.triggerValue }} 产量抽 1 次</span>
                                <span v-else-if="row.triggerType==='按批次'">每 {{ row.triggerValue }} 批抽 1 次</span>
                                <span v-else>每 {{ row.triggerValue }} 分钟抽 1 次</span>
                            </template>
                        </el-table-column>
                        <el-table-column label="操作" width="150">
                            <template #default="{row}">
                                <el-button size="small" @click="editRule(row)">编辑</el-button>
                                <el-button size="small" type="danger" @click="deleteRule(row)">删除</el-button>
                            </template>
                        </el-table-column>
                    </el-table>
                </el-tab-pane>
            </el-tabs>

            <!-- 工程名称对话框 -->
            <el-dialog :append-to-body="false" v-model="showEngTypeDialog" :title="engTypeForm.id ? '编辑工程名称' : '新增工程名称'" width="450px">
                <el-form :model="engTypeForm" label-width="90px">
                    <el-form-item label="工程名称"><el-input v-model="engTypeForm.typeName" placeholder="如: 实装/DIP/检测" /></el-form-item>
                    <el-form-item label="巡检频率"><el-input-number v-model="engTypeForm.inspectionFrequency" :min="1" :max="99" style="width:100%" /><span style="margin-left:8px;color:#999;font-size:12px">1=每批必检，N=每N批巡检1次</span></el-form-item>
                </el-form>
                <template #footer>
                    <el-button @click="showEngTypeDialog=false">取消</el-button>
                    <el-button type="primary" @click="saveEngType">保存</el-button>
                </template>
            </el-dialog>

            <!-- 产品对话框 -->
            <el-dialog :append-to-body="false" v-model="showProductDialog" :title="productForm.id ? '编辑基板' : '新增基板'" width="480px">
                <el-form :model="productForm" label-width="80px">
                    <el-form-item label="型号编码"><el-input v-model="productForm.productCode" placeholder="如: X2430DS51" /></el-form-item>
                    <el-form-item label="产品名称"><el-input v-model="productForm.productName" placeholder="如: ALINE基板" /></el-form-item>
                </el-form>
                <template #footer>
                    <el-button @click="showProductDialog=false">取消</el-button>
                    <el-button type="primary" @click="saveProduct">保存</el-button>
                </template>
            </el-dialog>

            <!-- 工序对话框 -->
            <el-dialog :append-to-body="false" v-model="showStationDialog" :title="stationForm.id ? '编辑工序' : '新增工序'" width="480px">
                <el-form :model="stationForm" label-width="90px">
                    <el-form-item label="基板型号">
                        <el-select v-model="stationForm.productCode" placeholder="选择基板" filterable @change="onNewStationProductChange" style="width:100%">
                            <el-option v-for="p in products" :key="p.id" :label="p.productCode+' '+p.productName" :value="p.productCode" />
                        </el-select>
                    </el-form-item>
                    <el-form-item label="工序名称"><el-input v-model="stationForm.stationName" placeholder="如: SMT贴片" /></el-form-item>
                    <el-form-item label="排序"><el-input-number v-model="stationForm.stationOrder" :min="1" /></el-form-item>
                    <el-form-item label="工程">
                        <el-select v-model="stationForm.engineeringTypeId" placeholder="选择工程" clearable style="width:100%">
                            <el-option v-for="et in engTypes" :key="et.id" :label="et.typeName" :value="et.id" />
                        </el-select>
                    </el-form-item>
                    <el-form-item label="需拍照"><el-switch v-model="stationForm.requirePhoto" active-text="手机端需拍照" /></el-form-item>
                    <el-form-item label="巡检员">
                        <el-select v-model="stationForm.inspectorIds" multiple filterable placeholder="选择合格巡检员" style="width:100%" collapse-tags collapse-tags-tooltip>
                            <el-option v-for="insp in qualifiedInspectors" :key="insp.employeeId" :label="insp.lastName+' ('+insp.employeeId+')'" :value="insp.employeeId" />
                        </el-select>
                    </el-form-item>
                </el-form>
                <template #footer>
                    <el-button @click="showStationDialog=false">取消</el-button>
                    <el-button type="primary" @click="saveStation">保存</el-button>
                </template>
            </el-dialog>

            <!-- 分配巡检员对话框 -->
            <el-dialog :append-to-body="false" v-model="showInspectorDialog" title="分配巡检员" width="480px">
                <p style="margin-bottom:12px;color:#606266">工序：<strong>{{ inspectorStationName }}</strong></p>
                <el-select v-model="selectedInspectorId" placeholder="选择合格巡检员" style="width:100%" filterable>
                    <el-option v-for="insp in qualifiedInspectors" :key="insp.employeeId" :label="insp.lastName+' ('+insp.employeeId+')'" :value="insp.employeeId" :disabled="isInspectorAssigned(insp.employeeId)" />
                </el-select>
                <template #footer>
                    <el-button @click="showInspectorDialog=false">取消</el-button>
                    <el-button type="primary" @click="assignInspector" :disabled="!selectedInspectorId">分配</el-button>
                </template>
            </el-dialog>

            <!-- 检查项对话框 -->
            <el-dialog :append-to-body="false" v-model="showCheckItemDialog" :title="checkItemForm.id ? '编辑检查项' : '新增检查项'" width="560px">
                <el-form :model="checkItemForm" label-width="90px">
                    <el-form-item label="所属工序">
                        <el-select v-model="checkItemForm.stationId" style="width:100%">
                            <el-option v-for="s in stations" :key="s.id" :label="s.stationName+' ('+s.productCode+')'" :value="s.id" />
                        </el-select>
                    </el-form-item>
                    <el-form-item label="名称"><el-input v-model="checkItemForm.itemName" /></el-form-item>
                    <el-form-item label="类别"><el-input v-model="checkItemForm.itemCategory" placeholder="如: 外观/尺寸/功能" /></el-form-item>
                    <el-form-item label="类型">
                        <el-radio-group v-model="checkItemForm.checkType">
                            <el-radio label="判定">判定(正常/异常)</el-radio>
                            <el-radio label="计量">计量(数值范围)</el-radio>
                        </el-radio-group>
                    </el-form-item>
                    <el-form-item label="单位"><el-input v-model="checkItemForm.unit" placeholder="如: mm" /></el-form-item>
                    <el-form-item label="正常范围"><div style="display:flex;gap:8px;align-items:center"><el-input-number v-model="checkItemForm.normalMin" :precision="2" placeholder="最小值" style="width:120px" /><span>-</span><el-input-number v-model="checkItemForm.normalMax" :precision="2" placeholder="最大值" style="width:120px" /></div></el-form-item>
                    <el-form-item label="需拍照"><el-switch v-model="checkItemForm.requirePhoto" /></el-form-item>
                    <el-form-item label="YOLO标签"><el-select v-model="checkItemForm.expectedDetections" clearable style="width:100%"><el-option label="贴片偏移(offset)" value="offset" /><el-option label="元件极性(polarity)" value="polarity" /><el-option label="虚焊/假焊(cold_solder)" value="cold_solder" /><el-option label="焊点光泽(solder_shine)" value="solder_shine" /><el-option label="桥接/短路(bridge_short)" value="bridge_short" /></el-select></el-form-item>
                    <el-form-item label="排序"><el-input-number v-model="checkItemForm.sortOrder" :min="1" /></el-form-item>
                </el-form>
                <template #footer>
                    <el-button @click="showCheckItemDialog=false">取消</el-button>
                    <el-button type="primary" @click="saveCheckItem">保存</el-button>
                </template>
            </el-dialog>

            <!-- 抽检规则对话框 -->
            <el-dialog :append-to-body="false" v-model="showRuleDialog" :title="ruleForm.id ? '编辑规则' : '新增规则'" width="480px">
                <el-form :model="ruleForm" label-width="90px">
                    <el-form-item label="基板型号"><el-input v-model="ruleForm.productCode" placeholder="如: X2430DS51" /></el-form-item>
                    <el-form-item label="触发类型">
                        <el-select v-model="ruleForm.triggerType" style="width:100%">
                            <el-option label="按产量" value="按产量" /><el-option label="按批次" value="按批次" /><el-option label="按时间" value="按时间" />
                        </el-select>
                    </el-form-item>
                    <el-form-item label="触发值"><el-input-number v-model="ruleForm.triggerValue" :min="1" style="width:100%" /><span style="margin-left:8px;color:#999;font-size:12px" v-if="ruleForm.triggerType==='按产量'">单位：产量（每 {{ ruleForm.triggerValue }} 产量抽 1 次）</span><span style="margin-left:8px;color:#999;font-size:12px" v-else-if="ruleForm.triggerType==='按批次'">单位：批次（每 {{ ruleForm.triggerValue }} 批抽 1 次）</span><span style="margin-left:8px;color:#999;font-size:12px" v-else>单位：分钟（每 {{ ruleForm.triggerValue }} 分钟抽 1 次）</span></el-form-item>
                    <el-form-item label="抽检数量"><el-input-number v-model="ruleForm.sampleCount" :min="1" /></el-form-item>
                </el-form>
                <template #footer>
                    <el-button @click="showRuleDialog=false">取消</el-button>
                    <el-button type="primary" @click="saveRule">保存</el-button>
                </template>
            </el-dialog>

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
        </div>
    `,
    data() {
        return {
            activeTab: 'products',
            products: [], stations: [], checkItems: [], rules: [],
            productSearch: '', stationProductFilter: '', checkItemStationFilter: null, ruleProductFilter: '',
            showProductDialog: false, showStationDialog: false,
            showCheckItemDialog: false, showRuleDialog: false,
            productForm: {}, stationForm: {}, checkItemForm: {}, ruleForm: {},
            engTypes: [], showEngTypeDialog: false, engTypeForm: {},
            stationEngFilter: '',
            qualifiedInspectors: [],
            showInspectorDialog: false, selectedInspectorId: '', inspectorStationId: null, inspectorStationName: '',
            showRefPhotoDialog: false, refPhotoCheckItemId: null, refPhotoCheckItemName: '',
            refPhotos: [], qcApiBase: window.__QC_API__
        };
    },
    async mounted() {
        await Promise.all([this.loadEngTypes(), this.loadProducts(), this.loadStations(), this.loadCheckItems(), this.loadRules(), this.loadInspectors()]);
    },
    methods: {
        // Engineering Types
        async loadEngTypes() {
            try {
                const res = await api.get('/engineering-types');
                this.engTypes = Array.isArray(res) ? res : (res.items || []);
            } catch (e) { console.error('加载工程名称失败', e); }
        },
        getStationCount(engTypeId) {
            return this.stations.filter(s => s.engineeringTypeId === engTypeId).length;
        },
        async saveEngType() {
            if (!this.engTypeForm.typeName.trim()) return;
            var data = { typeName: this.engTypeForm.typeName.trim(), inspectionFrequency: this.engTypeForm.inspectionFrequency || 1 };
            if (this.engTypeForm.id) {
                await api.put('/engineering-types', this.engTypeForm.id, data);
            } else {
                await api.post('/engineering-types', data);
            }
            this.showEngTypeDialog = false;
            await this.loadEngTypes();
        },
        editEngType(r) {
            this.engTypeForm = { id: r.id, typeName: r.typeName, inspectionFrequency: r.inspectionFrequency || 1 };
            this.showEngTypeDialog = true;
        },
        async deleteEngType(r) {
            await ElementPlus.ElMessageBox.confirm('确认删除?', '提示', { type: 'warning' });
            await api.delete('/engineering-types', r.id);
            await this.loadEngTypes();
        },
        // Products
        async loadProducts() {
            const res = await api.get('/products');
            this.products = res.items || [];
        },
        editProduct(r) { this.productForm = { id: r.id, productCode: r.productCode, productName: r.productName }; this.showProductDialog = true; },
        async saveProduct() {
            if (this.productForm.id) await api.put('/products', this.productForm.id, this.productForm);
            else await api.post('/products', this.productForm);
            this.showProductDialog = false;
            await this.loadProducts();
        },
        async deleteProduct(r) {
            await ElementPlus.ElMessageBox.confirm('确认删除?', '提示', { type: 'warning' });
            await api.delete('/products', r.id);
            await this.loadProducts();
        },
        // Stations
        async loadStations() {
            const params = {};
            if (this.stationProductFilter) params.productCode = this.stationProductFilter;
            if (this.stationEngFilter) params.engineeringTypeId = this.stationEngFilter;
            const res = await api.get('/stations', params);
            this.stations = Array.isArray(res) ? res : (res.items || []);
        },
        editStation(r) {
            const inspIds = (r.inspectors || []).map(i => i.employeeId);
            this.stationForm = { id: r.id, productCode: r.productCode, stationName: r.stationName, stationOrder: r.stationOrder, engineeringTypeId: r.engineeringTypeId || 0, inspectorIds: inspIds, requirePhoto: r.requirePhoto || false };
            this.showStationDialog = true;
        },
        async saveStation() {
            const saveData = { productCode: this.stationForm.productCode, stationName: this.stationForm.stationName, stationOrder: this.stationForm.stationOrder, engineeringTypeId: this.stationForm.engineeringTypeId || 0, requirePhoto: this.stationForm.requirePhoto };
            let stationId = this.stationForm.id;
            if (stationId) {
                await api.put('/stations', stationId, saveData);
            } else {
                const res = await api.post('/stations', saveData);
                stationId = res.id;
            }
            // Sync inspector assignments
            const selectedIds = this.stationForm.inspectorIds || [];
            const currentStation = this.stations.find(s => s.id === stationId) || {};
            const currentIds = (currentStation.inspectors || []).map(i => i.employeeId);
            // Remove unselected inspectors
            for (const empId of currentIds) {
                if (!selectedIds.includes(empId)) {
                    const mapping = (currentStation.inspectors || []).find(i => i.employeeId === empId);
                    if (mapping) await api.delete('/station-inspectors', mapping.id);
                }
            }
            // Add newly selected inspectors
            for (const empId of selectedIds) {
                if (!currentIds.includes(empId)) {
                    await api.post('/station-inspectors', { stationId, employeeId: empId });
                }
            }
            this.showStationDialog = false;
            await this.loadStations();
        },
        async deleteStation(r) {
            await ElementPlus.ElMessageBox.confirm('确认删除?', '提示', { type: 'warning' });
            await api.delete('/stations', r.id);
            await this.loadStations();
        },
        onNewStationProductChange(code) {
            if (!this.stationForm.id && code) {
                const maxOrder = this.stations.filter(s => s.productCode === code).reduce((m, s) => Math.max(m, s.stationOrder), 0);
                this.stationForm.stationOrder = maxOrder + 1;
            }
        },
        // Check Items
        async loadCheckItems() {
            const params = {};
            if (this.checkItemStationFilter) params.stationId = this.checkItemStationFilter;
            const res = await api.get('/check-items', params);
            this.checkItems = res.items || [];
            // 加载参考图计数
            await Promise.all(this.checkItems.map(async (ci) => {
                try {
                    const refs = await api.get('/check-items/' + ci.id + '/reference-photos');
                    ci.referencePhotos = Array.isArray(refs) ? refs : (refs.items || []);
                } catch (e) { ci.referencePhotos = []; }
            }));
        },
        editCheckItem(r) { this.checkItemForm = { ...r }; this.showCheckItemDialog = true; },
        async saveCheckItem() {
            if (this.checkItemForm.id) await api.put('/check-items', this.checkItemForm.id, this.checkItemForm);
            else await api.post('/check-items', this.checkItemForm);
            this.showCheckItemDialog = false;
            await this.loadCheckItems();
        },
        async deleteCheckItem(r) {
            await ElementPlus.ElMessageBox.confirm('确认删除?', '提示', { type: 'warning' });
            await api.delete('/check-items', r.id);
            await this.loadCheckItems();
        },
        // Rules
        async loadRules() {
            const params = {};
            if (this.ruleProductFilter) params.productCode = this.ruleProductFilter;
            const res = await api.get('/sampling-rules', params);
            this.rules = res.items || [];
        },
        editRule(r) { this.ruleForm = { ...r }; this.showRuleDialog = true; },
        async saveRule() {
            if (!this.ruleForm.productCode || !this.ruleForm.triggerType) {
                ElementPlus.ElMessage.warning('请填写完整');
                return;
            }
            try {
                if (this.ruleForm.id) {
                    await api.put('/sampling-rules', this.ruleForm.id, this.ruleForm);
                    ElementPlus.ElMessage.success('规则更新成功');
                } else {
                    await api.post('/sampling-rules', this.ruleForm);
                    ElementPlus.ElMessage.success('规则创建成功');
                }
                this.showRuleDialog = false;
                await this.loadRules();
                window.dispatchEvent(new CustomEvent('quality-data-changed'));
            } catch (e) {
                ElementPlus.ElMessage.error('保存失败: ' + (e.message || e));
            }
        },
        async deleteRule(r) {
            try {
                await ElementPlus.ElMessageBox.confirm('确认删除抽检规则 ' + r.productCode + ' ?', '提示', { type: 'warning' });
                await api.delete('/sampling-rules', r.id);
                ElementPlus.ElMessage.success('删除成功');
                await this.loadRules();
                window.dispatchEvent(new CustomEvent('quality-data-changed'));
            } catch (e) {
                if (e && e === 'cancel') return;
                ElementPlus.ElMessage.error('删除失败');
            }
        },
        // Inspectors
        async loadInspectors() {
            try {
                const res = await api.get('/inspectors');
                this.qualifiedInspectors = Array.isArray(res) ? res : (res.items || []);
            } catch (e) { console.error('加载合格巡检员失败', e); }
        },
        openAssignInspector(row) {
            this.inspectorStationId = row.id;
            this.inspectorStationName = row.stationName + ' (' + row.productCode + ')';
            this.selectedInspectorId = '';
            this.showInspectorDialog = true;
        },
        isInspectorAssigned(employeeId) {
            const station = this.stations.find(s => s.id === this.inspectorStationId);
            if (!station || !station.inspectors) return false;
            return station.inspectors.some(i => i.employeeId === employeeId);
        },
        async assignInspector() {
            if (!this.selectedInspectorId) return;
            await api.post('/station-inspectors', { stationId: this.inspectorStationId, employeeId: this.selectedInspectorId });
            this.showInspectorDialog = false;
            await this.loadStations();
        },
        async removeInspector(stationId, mappingId) {
            await ElementPlus.ElMessageBox.confirm('确认移除该巡检员?', '提示', { type: 'warning' });
            await api.delete('/station-inspectors', mappingId);
            await this.loadStations();
        },
        // Reference Photos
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
    }
};
