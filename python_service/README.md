# PetPilot Python Service

`python_service` 是 PetPilot 的本地 AI 推理服务（FastAPI + Pydantic + PydanticAI）。

## 功能概览

- 提供健康检查与聊天 API：`/health`、`/chat`
- `/chat` 统一输出动作协议：`message | tool-call | error`
- Tool Call 白名单（4个）：
  - `get_system_status`
  - `list_top_processes`（`arguments.count` 自动夹断到 1-8）
  - `scan_suspicious_processes`
  - `get_time`
- 可选归档请求/响应 JSON 到本地目录
- 可选从客户端 SQLite 只读最近历史作为上下文
- 支持 Logfire 观测（可通过环境变量或 YAML 配置）

## 启动方式

```powershell
cd E:\code\PetPilot\python_service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
```

1. 复制配置模板（建议）

```powershell
Copy-Item .\config\config.yaml.bak .\config\app.yaml
```

2. 启动服务

```powershell
python .\serve.py --host 127.0.0.1 --port 8765 --config .\config\app.yaml
```

也可以直接：

```powershell
.\start.ps1 --config .\config\app.yaml
```

## API 协议

### `GET /health`

返回：

```json
{"status":"ok"}
```

### `POST /chat`

请求示例：

```json
{
  "user_input": "看看CPU和内存",
  "history": ["你：在吗", "派派：我在呢"],
  "system_prompt": "你是用户的专属桌面宠物助手...",
  "model": "qwen3.5:4b",
  "temperature": 0.3,
  "upstream_base_url": "http://127.0.0.1:11434/v1",
  "upstream_api_key": "ollama",
  "timeout_seconds": 45,
  "client_id": "client_xxx",
  "session_id": "session_xxx"
}
```

返回示例（message）：

```json
{
  "action": "message",
  "message": "我在这儿，要我现在帮你看系统状态吗？",
  "source": "upstream",
  "latency_ms": 132,
  "session_id": "session_xxx",
  "request_id": "a1b2c3d4"
}
```

返回示例（tool-call）：

```json
{
  "action": "tool-call",
  "tool": "list_top_processes",
  "arguments": {"count": 3},
  "source": "upstream",
  "latency_ms": 187,
  "session_id": "session_xxx",
  "request_id": "a1b2c3d4"
}
```

返回示例（error）：

```json
{
  "action": "error",
  "error_code": "upstream_error",
  "error_message": "上游模型暂时不可用，请稍后重试。",
  "source": "upstream",
  "latency_ms": 901,
  "session_id": "session_xxx",
  "request_id": "a1b2c3d4"
}
```

## 配置优先级

1. 环境变量（最高优先级）
2. `PETPILOT_CONFIG_FILE` 指向的 YAML
3. `%USERPROFILE%\.config\petpilot\python_service.yaml`
4. `python_service/config/app.yaml`
5. 代码默认值

说明：`serve.py --config xxx.yaml` 本质上会设置 `PETPILOT_CONFIG_FILE`。

## 常用配置项（YAML）

- `defaults.model`
- `defaults.upstream_base_url`
- `defaults.upstream_api_key`
- `logfire.enabled`
- `logfire.token`
- `logfire.service_name`
- `logfire.environment`
- `logfire.send_to_logfire`
- `logfire.instrument_fastapi`
- `storage.archive_enabled`
- `storage.archive_dir`
- `storage.server_history_enabled`
- `storage.db_path`
- `storage.history_items`

## 鉴权说明

当前 `/chat` 与 `/health` 默认不做服务端 Bearer 强鉴权。

- 客户端里 `PythonServiceToken` 字段仍可保留为后续扩展
- 现阶段建议把鉴权作为独立模块再引入，不混入业务路径

## Apifox 文件

- `python_service/apifox/petpilot-python-service.openapi.json`
- `python_service/apifox/postman_environment.local.json`
- `python_service/apifox/chat.request.sample.json`
