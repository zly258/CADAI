<!--
统一 Release 模板（新版本使用；历史 Release 不回改）
产品：CADAI    仓库：https://github.com/zly258/CADAI
  产品特有说明：
  - 标题：CADAI v{{VERSION}}（Tag 与标题统一为 v{{VERSION}}，不加日期/后缀）
  - 资产：`CADAI-Setup-v{{VERSION}}.exe`（安装包）、`CADAI-v{{VERSION}}-AutoCAD2019-2026.zip`（免安装）
  - 安装说明必须注明：安装/构建前完全退出 AutoCAD；安装程序部署到
    `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`
强制约定：
  1. 中文在前，English 在后；只写实际改动，不适用的小节整段删除（不留空标题）。
  2. 小节顺序固定：摘要 → 新增 → 修复 → 变更 → 下载与校验 → 安装与升级 → 兼容性。
  3. 资产表文件名与 Release 实际附件逐字一致；沿用旧版本未重新上传的附件要明确注明。
  4. SHA-256 放在「下载与校验」代码块，格式：<64位小写hash>␠␠<文件名>。
  5. 链接使用完整 GitHub URL；文末保留与上一版本的 Compare 链接。
  6. 兼容性行如实声明：net48 覆盖的 AutoCAD 版本取决于构建机 extern 引用，
     发布前用 PackageContents.xml 与实际构建产物核对，不要照抄默认文案。
-->

[简体中文](#zh) | [English](#en)

<a id="zh"></a>
## 简体中文

**{{SUMMARY_ZH}}**

### 新增

- {{ADDED_ZH}}

### 修复

- {{FIXED_ZH}}

### 变更

- {{CHANGED_ZH}}

### 下载与校验

| 文件 | 平台 / 目标环境 | 说明 |
|---|---|---|
| `{{ASSET_1}}` | {{TARGET_1}} | {{NOTE_1}} |

```text
{{SHA256_1}}  {{ASSET_1}}
```

### 安装与升级

1. {{INSTALL_STEP_ZH}}（安装前完全退出 AutoCAD；安装程序部署到 `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`）

### 兼容性

- AutoCAD 2019–2024（net48）/ 2025–2026（net8.0-windows），Windows 10/11 x64

**完整变更记录**：https://github.com/zly258/CADAI/compare/{{PREV_TAG}}...{{TAG}}

---

<a id="en"></a>
## English

**{{SUMMARY_EN}}**

### Added

- {{ADDED_EN}}

### Fixed

- {{FIXED_EN}}

### Changed

- {{CHANGED_EN}}

### Downloads & Verification

| File | Platform / Target | Notes |
|---|---|---|
| `{{ASSET_1}}` | {{TARGET_1}} | {{NOTE_1_EN}} |

```text
{{SHA256_1}}  {{ASSET_1}}
```

### Install / Upgrade

1. {{INSTALL_STEP_EN}} (fully exit AutoCAD before installing; the installer deploys to `C:\Program Files\Autodesk\ApplicationPlugins\CADAI.bundle`)

### Compatibility

- AutoCAD 2019–2024 (net48) / 2025–2026 (net8.0-windows), Windows 10/11 x64

**Full changelog**: https://github.com/zly258/CADAI/compare/{{PREV_TAG}}...{{TAG}}
