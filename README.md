# PetPilot

PetPilot 是一个本地桌面宠物助手（WPF + Python FastAPI + PydanticAI），支持宠物互动、系统工具调用、聊天归档与本地可观测。

## 当前实现状态（2026-04-12）

- 交互分层：
  - 鼠标悬浮宠物显示互动面板：`喂食 / 打工 / 聊天 / 商店`
  - 右键菜单只保留系统相关入口：`设置 / 聊天 / 系统状态 / 高占用进程 / 安全扫描`
- 经济与外观：
  - 独立衣柜与商店窗口（分类：食物、衣服、帽子、围巾）
  - 先买后喂：喂食只消耗背包库存
  - 主题/帽子/围巾装备与持久化
  - 支持导入自定义角色图片并持久化
- AI 协议统一：Python `/chat` 只返回 `message | tool-call | error`
- Tool Call 白名单：`get_system_status`、`list_top_processes`、`scan_suspicious_processes`、`get_time`
- 聊天记录：客户端写入 SQLite；Python 只读最近历史作为上下文（读失败回退请求内 history）
- 稳定性：客户端托管 Python 子进程（健康检查 + 复用已运行实例）

## 目录结构

- `src/PetPilot.App`：WPF 桌面应用
- `src/PetPilot.Application`：应用层契约（含 `ChatHistory` 接口）
- `src/PetPilot.Domain`：领域模型
- `src/PetPilot.Infrastructure`：基础设施实现（含 SQLite 聊天存储）
- `python_service`：Python AI 服务（FastAPI + PydanticAI）
- `docs`：架构、开发日志与扩展说明
- `scripts`：启动/停止/发布脚本

## 快速启动

1. 准备 Python 服务配置（本地文件，不入 Git）

```powershell
cd E:\code\PetPilot\python_service
Copy-Item .\config\config.yaml.bak .\config\app.yaml
```

2. 安装并启动 Python 服务

```powershell
cd E:\code\PetPilot\python_service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
python .\serve.py --host 127.0.0.1 --port 8765 --config .\config\app.yaml
```

3. 启动桌面端

```powershell
cd E:\code\PetPilot
dotnet run --project .\src\PetPilot.App\PetPilot.App.csproj
```

## 配置与数据

- Python 本地配置：`python_service/config/app.yaml`（已在 `.gitignore` 中）
- Python 配置模板：`python_service/config/config.yaml.bak`
- 客户端设置：`%LOCALAPPDATA%/PetPilot/ai-chat-settings.json`
- 客户端资料：`%LOCALAPPDATA%/PetPilot/pet-profile.json`
- 聊天库默认：`%LOCALAPPDATA%/PetPilot/chat-history.db`

## 文档索引

- `docs/架构设计-v3.md`
- `docs/开发日志.md`
- `docs/外观与换装扩展指南.md`
- `python_service/README.md`
