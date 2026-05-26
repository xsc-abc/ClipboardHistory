# ClipboardHistory - Windows 剪贴板历史管理软件

## Basic Info
| Item | Value |
|------|-------|
| 项目路径 | C:\Users\ZhuanZ\Documents\剪切板\ClipboardHistory\ |
| 技术栈 | .NET 8 WPF + SQLite + Win32 API |
| 构建状态 | ✅ 编译零错误零警告 |

## Round 1: 项目搭建与核心功能
- 剪贴板监控：每 500ms 轮询，自动记录文字和图片（SHA256 去重）
- 图片存储：复制图片时保存为 PNG 到 %LOCALAPPDATA%\ClipboardHistory\Images\
- 历史列表：时间降序排列，置顶项优先
- 实时搜索、置顶/删除/复制操作
- 存储策略：按时间（1/3/5天）或按数量（100/150/300条）
- 系统托盘 + 全局快捷键 Alt+V

## Round 2: Bug 修复与 UX 改进
- 快捷键冲突：Win+Z → **Alt+V**
- 窗口拖拽 + 缩放：顶栏 DragMove() + 四边四角缩放边框
- 单实例保护：Mutex 互斥锁，第二实例静默退出
- UI 主题色：淡绿 → 白色 + 浅蓝（#64B5F6）

## Round 3: 列表交互与 UI 精修
| 改动 | 描述 |
|------|------|
| **光标修复** | 列表区域 PreviewMouseMove 强制 Arrow，避免缩放箭头残留 |
| **⋮ 菜单** | 三按钮合并为一个 ⋮，**左键点击**弹出置顶/删除菜单 |
| **点击复制** | 点击任意记录条立即复制内容到剪贴板 |
| **标题简化** | 去掉 📋 图标 |
| **圆角增大** | 窗口 20px / 设置面板 14px / 底部 20px |
| **搜索框** | 🔍 图标改为文字"搜索" |
| **字体** | 全局 Microsoft YaHei UI 更简约 |
| **阴影** | 去除 DropShadow，纯边框界定更干净 |
