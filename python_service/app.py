from __future__ import annotations

import logging
import os
import re
import json
import sqlite3
import threading
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Literal, TypeAlias
from uuid import uuid4

from fastapi import FastAPI
from pydantic import BaseModel, ConfigDict, Field, field_validator
from pydantic_ai import Agent
from pydantic_ai.exceptions import ModelHTTPError
from pydantic_ai.models.openai import OpenAIChatModel
from pydantic_ai.output import PromptedOutput
from pydantic_ai.providers.openai import OpenAIProvider

try:
    import yaml
except Exception:  # pragma: no cover - optional dependency guard
    yaml = None

CONFIG_FILE_ENV = "PETPILOT_CONFIG_FILE"


def _resolve_config_path() -> Path | None:
    explicit = os.getenv(CONFIG_FILE_ENV, "").strip()
    if explicit:
        explicit_path = Path(explicit).expanduser()
        return explicit_path if explicit_path.is_file() else None

    candidates = (
        Path.home() / ".config" / "petpilot" / "python_service.yaml",
        Path(__file__).resolve().parent / "config" / "app.yaml",
    )
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return None


def _load_yaml_config() -> tuple[dict[str, Any], Path | None]:
    config_path = _resolve_config_path()
    if config_path is None or yaml is None:
        return {}, config_path

    try:
        with config_path.open("r", encoding="utf-8") as f:
            loaded = yaml.safe_load(f)
    except Exception:
        return {}, config_path

    return (loaded if isinstance(loaded, dict) else {}), config_path


RAW_CONFIG, ACTIVE_CONFIG_FILE = _load_yaml_config()


def _get_config_value(path: tuple[str, ...], default: Any = None) -> Any:
    node: Any = RAW_CONFIG
    for key in path:
        if not isinstance(node, dict) or key not in node:
            return default
        node = node[key]
    return node


def _read_env_or_config_str(
    env_name: str,
    config_path: tuple[str, ...],
    default: str,
    *,
    allow_empty: bool = False,
) -> str:
    env_raw = os.getenv(env_name)
    if env_raw is not None:
        env_value = env_raw.strip()
        if env_value or allow_empty:
            return env_value

    config_raw = _get_config_value(config_path)
    if isinstance(config_raw, str):
        config_value = config_raw.strip()
        if config_value or allow_empty:
            return config_value
    return default


def _parse_bool(value: Any, default: bool) -> bool:
    if isinstance(value, bool):
        return value
    if isinstance(value, (int, float)):
        return bool(value)
    if isinstance(value, str):
        normalized = value.strip().lower()
        if normalized in {"1", "true", "yes", "on"}:
            return True
        if normalized in {"0", "false", "no", "off"}:
            return False
    return default

BUILTIN_SYSTEM_PROMPT = (
    "你是用户的专属桌面宠物助手。"
    "请使用自然、温暖、简洁的中文回复，优先直接回答问题。"
    "避免夸张叠词、避免连续称呼“主人主人”、避免过多表情符号。"
    "当请求超出当前能力（例如联网检索）时，先诚实说明限制，再给出当前可执行的替代方案。"
    "不要主动出题，不要长篇推理，不要自问自答。"
)
DEFAULT_SYSTEM_PROMPT = _read_env_or_config_str(
    "PETPILOT_DEFAULT_SYSTEM_PROMPT",
    ("defaults", "system_prompt"),
    BUILTIN_SYSTEM_PROMPT,
)
DEFAULT_MODEL = _read_env_or_config_str("PETPILOT_DEFAULT_MODEL", ("defaults", "model"), "qwen3.5:4b")
DEFAULT_UPSTREAM_BASE_URL = _read_env_or_config_str(
    "PETPILOT_DEFAULT_BASE_URL",
    ("defaults", "upstream_base_url"),
    "http://127.0.0.1:11434/v1",
)
DEFAULT_UPSTREAM_API_KEY = _read_env_or_config_str("PETPILOT_DEFAULT_API_KEY", ("defaults", "upstream_api_key"), "ollama")
DEFAULT_LOGFIRE_SERVICE_NAME = _read_env_or_config_str(
    "PETPILOT_LOGFIRE_SERVICE_NAME",
    ("logfire", "service_name"),
    "petpilot-python-service",
)
DEFAULT_LOGFIRE_ENV = _read_env_or_config_str("PETPILOT_LOGFIRE_ENV", ("logfire", "environment"), "local")


def read_optional_positive_int(env_name: str, config_path: tuple[str, ...] | None = None) -> int | None:
    env_raw = os.getenv(env_name)
    raw: str | None = env_raw.strip() if env_raw is not None else None
    if not raw and config_path:
        config_raw = _get_config_value(config_path)
        if config_raw is not None:
            raw = str(config_raw).strip()
    if not raw:
        return None
    try:
        value = int(raw)  # type: ignore[arg-type]
    except ValueError:
        return None
    return value if value > 0 else None


def read_env_bool(env_name: str, default: bool, config_path: tuple[str, ...] | None = None) -> bool:
    env_raw = os.getenv(env_name)
    if env_raw is not None and env_raw.strip():
        return _parse_bool(env_raw, default)
    if config_path:
        return _parse_bool(_get_config_value(config_path), default)
    return default


MAX_USER_INPUT_LEN = read_optional_positive_int("PETPILOT_MAX_USER_INPUT_LEN", ("limits", "max_user_input_len"))
MAX_SYSTEM_PROMPT_LEN = read_optional_positive_int("PETPILOT_MAX_SYSTEM_PROMPT_LEN", ("limits", "max_system_prompt_len"))
MAX_MODEL_NAME_LEN = read_optional_positive_int("PETPILOT_MAX_MODEL_NAME_LEN", ("limits", "max_model_name_len"))
MAX_UPSTREAM_BASE_URL_LEN = read_optional_positive_int(
    "PETPILOT_MAX_UPSTREAM_BASE_URL_LEN",
    ("limits", "max_upstream_base_url_len"),
)
MAX_UPSTREAM_API_KEY_LEN = read_optional_positive_int("PETPILOT_MAX_UPSTREAM_API_KEY_LEN", ("limits", "max_upstream_api_key_len"))

ALLOWED_TOOLS = {"get_system_status", "list_top_processes", "scan_suspicious_processes", "get_time"}
TOOL_UNSUPPORTED_ERROR_MARKERS = (
    "does not support tools",
    "doesn't support tools",
    "tool calling is not supported",
    "tool_calls is not supported",
)
MODEL_TOOL_SUPPORT_CACHE: dict[str, bool] = {}

THINK_BLOCK_RE = re.compile(r"<think>[\s\S]*?</think>", re.IGNORECASE)
SAFE_ID_RE = re.compile(r"^[A-Za-z0-9._:-]{1,128}$")

DEFAULT_CHAT_ARCHIVE_ENABLED = read_env_bool(
    "PETPILOT_CHAT_ARCHIVE_ENABLED",
    True,
    ("storage", "archive_enabled"),
)
DEFAULT_CHAT_ARCHIVE_DIR = _read_env_or_config_str(
    "PETPILOT_CHAT_ARCHIVE_DIR",
    ("storage", "archive_dir"),
    str((Path(__file__).resolve().parent / "archives" / "chat").resolve()),
)
DEFAULT_SERVER_HISTORY_ENABLED = read_env_bool(
    "PETPILOT_SERVER_HISTORY_ENABLED",
    True,
    ("storage", "server_history_enabled"),
)
DEFAULT_SERVER_HISTORY_DB_PATH = (
    os.getenv("PETPILOT_CHAT_HISTORY_DB_PATH", "").strip()
    or _read_env_or_config_str(
        "PETPILOT_SERVER_HISTORY_DB_PATH",
        ("storage", "db_path"),
        str((Path(__file__).resolve().parent / "data" / "chat_sessions.db").resolve()),
    )
)
DEFAULT_SERVER_HISTORY_ITEMS = read_optional_positive_int(
    "PETPILOT_SERVER_HISTORY_ITEMS",
    ("storage", "history_items"),
) or 20


def _utc_now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def _normalize_optional_id(value: str | None) -> str | None:
    if not value:
        return None
    cleaned = value.strip()
    if not cleaned:
        return None
    if not SAFE_ID_RE.match(cleaned):
        return None
    return cleaned


def _sanitize_path_segment(value: str) -> str:
    if not value:
        return "unknown"
    return re.sub(r"[^A-Za-z0-9._-]", "_", value)


def _mask_secret(value: str | None) -> str:
    raw = (value or "").strip()
    if not raw:
        return ""
    if len(raw) <= 8:
        return "*" * len(raw)
    return f"{raw[:4]}{'*' * (len(raw) - 8)}{raw[-4:]}"


class ConversationStore:
    def __init__(self, db_path: Path):
        self.db_path = db_path
        self._lock = threading.Lock()
        self._conn: sqlite3.Connection | None = None
        if self.db_path.is_file():
            self._conn = sqlite3.connect(str(self.db_path), check_same_thread=False, timeout=5.0)
            self._conn.row_factory = sqlite3.Row
            self._conn.execute("PRAGMA busy_timeout=5000")

    def load_recent_history(self, client_id: str | None, limit_items: int) -> list[str]:
        normalized_client = _normalize_optional_id(client_id)
        if self._conn is None or not normalized_client:
            return []
        safe_limit = max(1, min(200, int(limit_items)))
        try:
            with self._lock:
                rows = self._conn.execute(
                    """
                    SELECT role, content
                    FROM chat_messages
                    WHERE client_id = ?
                    ORDER BY id DESC
                    LIMIT ?
                    """,
                    (normalized_client, safe_limit),
                ).fetchall()
        except sqlite3.Error:
            logger.exception("chat.history_read_failed client_id=%s", normalized_client)
            return []

        if not rows:
            return []
        lines: list[str] = []
        for row in reversed(rows):
            role = str(row["role"])
            content = str(row["content"])
            if role == "user":
                lines.append(f"你：{content}")
            else:
                lines.append(f"助手：{content}")
        return lines


def _init_conversation_store() -> ConversationStore | None:
    if not DEFAULT_SERVER_HISTORY_ENABLED:
        logger.info("conversation_store.disabled reason=config_switch")
        return None
    db_path = Path(DEFAULT_SERVER_HISTORY_DB_PATH).expanduser()
    try:
        store = ConversationStore(db_path)
        logger.info(
            "conversation_store.enabled mode=readonly db_path=%s history_items=%d",
            str(db_path),
            DEFAULT_SERVER_HISTORY_ITEMS,
        )
        return store
    except Exception:
        logger.exception("conversation_store.init_failed db_path=%s", str(db_path))
        return None

def _archive_chat_payload(
    request_id: str,
    session_id: str | None,
    client_id: str | None,
    history_source: str,
    req: "ChatRequest",
    response: "ChatResponse",
) -> None:
    if not DEFAULT_CHAT_ARCHIVE_ENABLED:
        return

    archive_root = Path(DEFAULT_CHAT_ARCHIVE_DIR).expanduser()
    day = datetime.now().strftime("%Y%m%d")
    sid = _sanitize_path_segment(session_id or "no_session")
    archive_dir = archive_root / day / sid
    archive_dir.mkdir(parents=True, exist_ok=True)

    payload = {
        "request_id": request_id,
        "archived_at": _utc_now_iso(),
        "session_id": session_id,
        "client_id": client_id,
        "history_source": history_source,
        "request": {
            "user_input": req.user_input,
            "system_prompt": req.system_prompt,
            "model": req.model,
            "temperature": req.temperature,
            "upstream_base_url": req.upstream_base_url,
            "upstream_api_key_masked": _mask_secret(req.upstream_api_key),
            "timeout_seconds": req.timeout_seconds,
        },
        "response": response.model_dump(mode="json"),
    }

    out_file = archive_dir / f"{datetime.now().strftime('%H%M%S')}_{request_id}.json"
    with out_file.open("w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, indent=2)


CONVERSATION_STORE: ConversationStore | None = None


def init_logger() -> logging.Logger:
    logger = logging.getLogger("petpilot.python_service")
    if logger.handlers:
        return logger

    log_level_name = _read_env_or_config_str("PETPILOT_LOG_LEVEL", ("logging", "level"), "INFO").upper()
    log_level = getattr(logging, log_level_name, logging.INFO)
    logger.setLevel(log_level)

    formatter = logging.Formatter("%(asctime)s %(levelname)s [%(name)s] %(message)s")

    stream_handler = logging.StreamHandler()
    stream_handler.setFormatter(formatter)
    logger.addHandler(stream_handler)

    log_file = _read_env_or_config_str("PETPILOT_LOG_FILE", ("logging", "file"), "", allow_empty=True)
    if log_file:
        try:
            file_handler = logging.FileHandler(log_file, encoding="utf-8")
            file_handler.setFormatter(formatter)
            logger.addHandler(file_handler)
        except Exception as exc:
            logger.warning("failed to open log file `%s`: %s", log_file, exc)

    logger.propagate = False
    return logger


logger = init_logger()
if ACTIVE_CONFIG_FILE:
    logger.info("config.loaded path=%s", str(ACTIVE_CONFIG_FILE))
elif os.getenv(CONFIG_FILE_ENV, "").strip():
    logger.warning("config.not_found path=%s", os.getenv(CONFIG_FILE_ENV, "").strip())

CONVERSATION_STORE = _init_conversation_store()


def init_logfire_observability(app: FastAPI) -> None:
    if not read_env_bool("PETPILOT_LOGFIRE_ENABLED", True, ("logfire", "enabled")):
        logger.info("logfire.disabled reason=env_switch")
        return

    token = os.getenv("LOGFIRE_TOKEN", "").strip() or _read_env_or_config_str(
        "PETPILOT_LOGFIRE_TOKEN",
        ("logfire", "token"),
        "",
        allow_empty=True,
    )
    if not token:
        logger.info("logfire.disabled reason=missing_token")
        return

    try:
        import logfire
    except Exception as exc:
        logger.warning("logfire.disabled reason=import_error error=%s", exc)
        return

    send_to_cloud = read_env_bool("PETPILOT_LOGFIRE_SEND_TO_LOGFIRE", True, ("logfire", "send_to_logfire"))

    try:
        logfire.configure(
            token=token,
            service_name=DEFAULT_LOGFIRE_SERVICE_NAME,
            environment=DEFAULT_LOGFIRE_ENV,
            send_to_logfire=send_to_cloud,
        )
        if hasattr(logfire, "instrument_pydantic_ai"):
            logfire.instrument_pydantic_ai()
        if read_env_bool("PETPILOT_LOGFIRE_INSTRUMENT_FASTAPI", True, ("logfire", "instrument_fastapi")) and hasattr(logfire, "instrument_fastapi"):
            try:
                logfire.instrument_fastapi(app)
            except Exception:
                logger.exception("logfire.fastapi_instrumentation_failed")
        logger.info(
            "logfire.enabled service=%s env=%s send_to_logfire=%s",
            DEFAULT_LOGFIRE_SERVICE_NAME,
            DEFAULT_LOGFIRE_ENV,
            send_to_cloud,
        )
    except Exception:
        logger.exception("logfire.init_failed")


class ChatRequest(BaseModel):
    model_config = ConfigDict(extra="ignore")

    user_input: str = Field(min_length=1)
    history: list[str] = Field(default_factory=list)
    system_prompt: str = Field(default=DEFAULT_SYSTEM_PROMPT)
    model: str = Field(default=DEFAULT_MODEL)
    temperature: float = Field(default=0.3, ge=0.0, le=2.0)
    upstream_base_url: str = Field(default=DEFAULT_UPSTREAM_BASE_URL)
    upstream_api_key: str = Field(default=DEFAULT_UPSTREAM_API_KEY)
    timeout_seconds: int = Field(default=45, ge=10, le=180)
    session_id: str | None = Field(default=None, max_length=128)
    client_id: str | None = Field(default=None, max_length=128)

    @field_validator("user_input")
    @classmethod
    def validate_user_input_len(cls, value: str) -> str:
        if MAX_USER_INPUT_LEN and len(value) > MAX_USER_INPUT_LEN:
            raise ValueError(f"user_input exceeds configured limit {MAX_USER_INPUT_LEN}")
        return value

    @field_validator("system_prompt")
    @classmethod
    def validate_system_prompt_len(cls, value: str) -> str:
        if MAX_SYSTEM_PROMPT_LEN and len(value) > MAX_SYSTEM_PROMPT_LEN:
            raise ValueError(f"system_prompt exceeds configured limit {MAX_SYSTEM_PROMPT_LEN}")
        return value

    @field_validator("model")
    @classmethod
    def validate_model_len(cls, value: str) -> str:
        if MAX_MODEL_NAME_LEN and len(value) > MAX_MODEL_NAME_LEN:
            raise ValueError(f"model exceeds configured limit {MAX_MODEL_NAME_LEN}")
        return value

    @field_validator("upstream_base_url")
    @classmethod
    def validate_upstream_base_url_len(cls, value: str) -> str:
        if MAX_UPSTREAM_BASE_URL_LEN and len(value) > MAX_UPSTREAM_BASE_URL_LEN:
            raise ValueError(f"upstream_base_url exceeds configured limit {MAX_UPSTREAM_BASE_URL_LEN}")
        return value

    @field_validator("upstream_api_key")
    @classmethod
    def validate_upstream_api_key_len(cls, value: str) -> str:
        if MAX_UPSTREAM_API_KEY_LEN and len(value) > MAX_UPSTREAM_API_KEY_LEN:
            raise ValueError(f"upstream_api_key exceeds configured limit {MAX_UPSTREAM_API_KEY_LEN}")
        return value


class ChatResponse(BaseModel):
    action: Literal["message", "tool-call", "error"]
    message: str | None = None
    tool: Literal["get_system_status", "list_top_processes", "scan_suspicious_processes", "get_time"] | None = None
    arguments: dict[str, Any] = Field(default_factory=dict)
    error_code: str | None = None
    error_message: str | None = None
    source: Literal["upstream", "fallback"]
    latency_ms: int
    session_id: str | None = None
    request_id: str | None = None


class AgentAction(BaseModel):
    action: Literal["message", "tool-call", "error"] = "message"
    message: str | None = None
    tool: str | None = None
    arguments: dict[str, Any] = Field(default_factory=dict)
    error_code: str | None = None
    error_message: str | None = None


class MessageActionOutput(BaseModel):
    action: Literal["message"] = "message"
    message: str = Field(min_length=1, max_length=4000)


class ToolCallActionOutput(BaseModel):
    action: Literal["tool-call"] = "tool-call"
    tool: Literal["get_system_status", "list_top_processes", "scan_suspicious_processes", "get_time"]
    arguments: dict[str, Any] = Field(default_factory=dict)


class ErrorActionOutput(BaseModel):
    action: Literal["error"] = "error"
    error_code: str = Field(default="upstream_error", max_length=128)
    error_message: str = Field(min_length=1, max_length=1000)


ResponseTypeUnion: TypeAlias = MessageActionOutput | ToolCallActionOutput | ErrorActionOutput


app = FastAPI(title="PetPilot Python AI Service", version="0.2.0")
# Apifox import compatibility: force OpenAPI 3.0.x output instead of 3.1.
app.openapi_version = "3.0.3"
init_logfire_observability(app)


@app.get("/health")
async def health() -> dict[str, str]:
    return {"status": "ok"}


@app.post("/chat", response_model=ChatResponse)
async def chat(req: ChatRequest) -> ChatResponse:
    started = time.perf_counter()
    request_id = uuid4().hex[:8]
    session_id = _normalize_optional_id(req.session_id)
    client_id = _normalize_optional_id(req.client_id)
    history_for_model = [x.strip() for x in req.history if x and x.strip()]
    history_source = "client"

    if CONVERSATION_STORE is not None:
        try:
            loaded_history = CONVERSATION_STORE.load_recent_history(client_id, DEFAULT_SERVER_HISTORY_ITEMS)
            if loaded_history:
                history_for_model = loaded_history
                history_source = "server"
            else:
                history_source = "client_fallback"
        except Exception:
            logger.exception("chat.history_load_failed rid=%s", request_id)
            history_source = "client_fallback"

    logger.info(
        "chat.start rid=%s sid=%s cid=%s history_source=%s model=%s base_url=%s history_count=%d input_len=%d",
        request_id,
        session_id or "-",
        client_id or "-",
        history_source,
        req.model.strip(),
        req.upstream_base_url.strip(),
        len(history_for_model),
        len(req.user_input),
    )

    upstream_action = await run_chat_agent(req, request_id=request_id, history_override=history_for_model)
    if upstream_action:
        action = normalize_agent_action(upstream_action)
        response = build_chat_response(
            action,
            source="upstream",
            latency_ms=elapsed_ms(started),
            session_id=session_id,
            request_id=request_id,
        )
        logger.info(
            "chat.end rid=%s source=%s action=%s tool=%s error_code=%s latency_ms=%d",
            request_id,
            response.source,
            response.action,
            response.tool or "-",
            response.error_code or "-",
            response.latency_ms,
        )
        try:
            _archive_chat_payload(
                request_id=request_id,
                session_id=session_id,
                client_id=client_id,
                history_source=history_source,
                req=req,
                response=response,
            )
        except Exception:
            logger.exception("chat.archive_failed rid=%s", request_id)
        return response

    fallback_action = AgentAction(action="message", message=create_pet_fallback(req.user_input))
    response = build_chat_response(
        fallback_action,
        source="fallback",
        latency_ms=elapsed_ms(started),
        session_id=session_id,
        request_id=request_id,
    )
    logger.warning(
        "chat.end rid=%s source=%s action=%s latency_ms=%d reason=no_upstream_action",
        request_id,
        response.source,
        response.action,
        response.latency_ms,
    )
    try:
        _archive_chat_payload(
            request_id=request_id,
            session_id=session_id,
            client_id=client_id,
            history_source=history_source,
            req=req,
            response=response,
        )
    except Exception:
        logger.exception("chat.archive_failed rid=%s", request_id)
    return response


def build_model(req: ChatRequest) -> OpenAIChatModel:
    provider = OpenAIProvider(
        base_url=req.upstream_base_url.strip().rstrip("/"),
        api_key=req.upstream_api_key.strip() or None,
    )
    return OpenAIChatModel(req.model.strip(), provider=provider)


def build_history_context(history: list[str]) -> str:
    cleaned = [x.strip() for x in history if x and x.strip()]
    if not cleaned:
        return ""
    return "最近对话：\n" + "\n".join(cleaned[-10:])


async def run_chat_agent(
    req: ChatRequest,
    request_id: str | None = None,
    history_override: list[str] | None = None,
) -> AgentAction | None:
    user_prompt = req.user_input.strip()
    history_context = build_history_context(history_override if history_override is not None else req.history)
    if history_context:
        user_prompt = f"{history_context}\n\n用户当前消息：{user_prompt}"

    system_prompts = [
        req.system_prompt or DEFAULT_SYSTEM_PROMPT,
        build_output_contract_prompt(),
    ]
    tools_enabled = should_enable_tools(req)
    upstream_errors: list[str] = []
    logger.info(
        "chat.route rid=%s strategy=single_agent tools_enabled=%s",
        request_id or "-",
        tools_enabled,
    )

    if tools_enabled:
        # First try native structured output with tool-calling enabled.
        try:
            native_agent = Agent(
                model=build_model(req),
                output_type=ResponseTypeUnion,
                system_prompt=system_prompts,
                tools=_init_tools(),
            )
            response = await native_agent.run(
                user_prompt,
                model_settings={
                    "temperature": min(req.temperature, 0.4),
                },
            )
            model_output = response.output
            logger.info("chat.model rid=%s stage=native status=ok", request_id or "-")
            return model_output_to_action(model_output)
        except ModelHTTPError as exc:
            if is_tools_unsupported_error(exc):
                set_tools_support(req, supports_tools=False)
                tools_enabled = False
                logger.warning(
                    "chat.model rid=%s stage=native status=tools_unsupported",
                    request_id or "-",
                )
            else:
                upstream_errors.append(f"native ModelHTTPError: {exc}")
                logger.warning(
                    "chat.model rid=%s stage=native status=model_http_error error=%s",
                    request_id or "-",
                    str(exc),
                )
        except Exception:
            upstream_errors.append("native agent failed")
            logger.exception("chat.model rid=%s stage=native status=exception", request_id or "-")

    # Fallback for models without tool-calling support (e.g. some local Ollama models).
    try:
        prompted_agent = Agent(
            model=build_model(req),
            output_type=PromptedOutput(ResponseTypeUnion),
            system_prompt=system_prompts,
            tools=_init_tools() if tools_enabled else (),
        )
        response = await prompted_agent.run(
            user_prompt,
            model_settings={
                "temperature": min(req.temperature, 0.4),
            },
        )
        model_output = response.output
        if tools_enabled:
            set_tools_support(req, supports_tools=True)
        logger.info("chat.model rid=%s stage=prompted status=ok tools_enabled=%s", request_id or "-", tools_enabled)
        return model_output_to_action(model_output)
    except ModelHTTPError as exc:
        if tools_enabled and is_tools_unsupported_error(exc):
            set_tools_support(req, supports_tools=False)
            logger.warning(
                "chat.model rid=%s stage=prompted status=tools_unsupported_retry_without_tools",
                request_id or "-",
            )
            try:
                prompted_agent = Agent(
                    model=build_model(req),
                    output_type=PromptedOutput(ResponseTypeUnion),
                    system_prompt=system_prompts,
                )
                response = await prompted_agent.run(
                    user_prompt,
                    model_settings={
                        "temperature": min(req.temperature, 0.4),
                    },
                )
                model_output = response.output
                logger.info("chat.model rid=%s stage=prompted_without_tools status=ok", request_id or "-")
                return model_output_to_action(model_output)
            except Exception:
                upstream_errors.append("prompted output (no tools) failed")
                logger.exception(
                    "chat.model rid=%s stage=prompted_without_tools status=exception",
                    request_id or "-",
                )
                return build_upstream_error_action(upstream_errors, request_id=request_id)
        upstream_errors.append(f"prompted ModelHTTPError: {exc}")
        logger.warning(
            "chat.model rid=%s stage=prompted status=model_http_error error=%s",
            request_id or "-",
            str(exc),
        )
        return build_upstream_error_action(upstream_errors, request_id=request_id)
    except Exception:
        upstream_errors.append("prompted output failed")
        logger.exception("chat.model rid=%s stage=prompted status=exception", request_id or "-")
        return build_upstream_error_action(upstream_errors, request_id=request_id)


def build_upstream_error_action(errors: list[str], request_id: str | None = None) -> AgentAction:
    # Keep user message concise; details are provided in debug fields.
    message = "上游模型暂时不可用，请稍后重试。"
    if any("validation" in x.lower() or "retry" in x.lower() for x in errors):
        message = "上游模型输出不稳定，请重试一次。"

    detail = "; ".join(x for x in errors if x).strip()
    if detail:
        logger.error("chat.upstream_error rid=%s details=%s", request_id or "-", detail)

    return AgentAction(
        action="error",
        error_code="upstream_error",
        error_message=message,
    )


def model_cache_key(req: ChatRequest) -> str:
    return f"{req.upstream_base_url.strip().rstrip('/')}|{req.model.strip().lower()}"


def should_enable_tools(req: ChatRequest) -> bool:
    return MODEL_TOOL_SUPPORT_CACHE.get(model_cache_key(req), True)


def set_tools_support(req: ChatRequest, supports_tools: bool) -> None:
    MODEL_TOOL_SUPPORT_CACHE[model_cache_key(req)] = supports_tools


def is_tools_unsupported_error(exc: ModelHTTPError) -> bool:
    error_text = str(exc).lower()
    return any(marker in error_text for marker in TOOL_UNSUPPORTED_ERROR_MARKERS)


def model_output_to_action(model_output: ResponseTypeUnion) -> AgentAction:
    if isinstance(model_output, MessageActionOutput):
        return AgentAction(action="message", message=model_output.message)

    if isinstance(model_output, ToolCallActionOutput):
        return AgentAction(action="tool-call", tool=model_output.tool, arguments=model_output.arguments or {})

    if isinstance(model_output, ErrorActionOutput):
        return AgentAction(action="error", error_code=model_output.error_code, error_message=model_output.error_message)

    return AgentAction(action="error", error_code="invalid_output", error_message="Model returned unsupported output type.")


def build_output_contract_prompt() -> str:
    return (
        "你只能输出三种动作之一：message、tool-call、error。"
        "仅当用户明确要求查看本机系统信息（状态、CPU/内存、进程、可疑进程、时间）时输出 tool-call。"
        "tool 只能是 get_system_status、list_top_processes、scan_suspicious_processes、get_time。"
        "list_top_processes 允许 arguments.count，范围 1-8；其他 tool 的 arguments 必须为空对象。"
        "普通聊天、问候、感谢、闲聊一律输出 message。"
        "对于无法直接完成的请求，message 要简短说明限制并提供替代建议，不要模板化撒娇，不要连续重复称呼。"
        "只有在确实无法继续时才输出 error，并填写 error_code 与 error_message。"
    )


def _safe_count(value: Any, default: int = 3) -> int:
    try:
        count = int(value)
    except (TypeError, ValueError):
        count = default
    return max(1, min(8, count))


def tool_get_system_status() -> dict[str, Any]:
    """Use when user asks for current CPU/memory/system load status."""
    return {"tool": "get_system_status", "arguments": {}}


def tool_list_top_processes(count: int = 3) -> dict[str, Any]:
    """Use when user asks for process list/high-usage processes."""
    return {"tool": "list_top_processes", "arguments": {"count": _safe_count(count)}}


def tool_scan_suspicious_processes() -> dict[str, Any]:
    """Use when user asks for suspicious process/security scan."""
    return {"tool": "scan_suspicious_processes", "arguments": {}}


def tool_get_time() -> dict[str, Any]:
    """Use when user asks for current time."""
    return {"tool": "get_time", "arguments": {}}


def _init_tools() -> tuple[Any, ...]:
    return (
        tool_get_system_status,
        tool_list_top_processes,
        tool_scan_suspicious_processes,
        tool_get_time,
    )


def build_chat_response(
    action: AgentAction,
    source: Literal["upstream", "fallback"],
    latency_ms: int,
    session_id: str | None = None,
    request_id: str | None = None,
) -> ChatResponse:
    if action.action == "tool-call":
        tool = (action.tool or "").strip()
        if tool not in ALLOWED_TOOLS:
            return ChatResponse(
                action="error",
                error_code="invalid_tool",
                error_message="Unsupported tool.",
                source=source,
                latency_ms=latency_ms,
                session_id=session_id,
                request_id=request_id,
            )
        return ChatResponse(
            action="tool-call",
            tool=tool,
            arguments=action.arguments or {},
            source=source,
            latency_ms=latency_ms,
            session_id=session_id,
            request_id=request_id,
        )

    if action.action == "error":
        return ChatResponse(
            action="error",
            error_code=(action.error_code or "upstream_error").strip() or "upstream_error",
            error_message=(action.error_message or "Model returned an error.").strip() or "Model returned an error.",
            source=source,
            latency_ms=latency_ms,
            session_id=session_id,
            request_id=request_id,
        )

    message = sanitize_reply(action.message or "")
    if not message:
        message = create_pet_fallback("")
    return ChatResponse(
        action="message",
        message=message,
        source=source,
        latency_ms=latency_ms,
        session_id=session_id,
        request_id=request_id,
    )


def normalize_agent_action(action: AgentAction) -> AgentAction:
    if action.action == "tool-call":
        tool = (action.tool or "").strip()
        if tool not in ALLOWED_TOOLS:
            return AgentAction(action="error", error_code="invalid_tool", error_message="Unsupported tool.")
        return AgentAction(action="tool-call", tool=tool, arguments=normalize_tool_arguments(tool, action.arguments or {}))

    if action.action == "error":
        return AgentAction(
            action="error",
            error_code=(action.error_code or "upstream_error").strip() or "upstream_error",
            error_message=(action.error_message or "Model returned an error.").strip() or "Model returned an error.",
        )

    message = sanitize_reply(action.message or "")
    if not message:
        return AgentAction(action="error", error_code="empty_message", error_message="Model returned empty message.")
    return AgentAction(action="message", message=message)


def normalize_tool_arguments(tool: str, arguments: dict[str, Any]) -> dict[str, Any]:
    if tool != "list_top_processes":
        return {}

    raw_count = arguments.get("count", 3)
    try:
        count = int(raw_count)
    except (TypeError, ValueError):
        count = 3
    return {"count": max(1, min(8, count))}


def sanitize_reply(raw: str) -> str | None:
    if not raw or not raw.strip():
        return None

    cleaned = THINK_BLOCK_RE.sub("", raw).replace("\r", "").strip()
    if not cleaned:
        return None

    cleaned = re.sub(r"\n{3,}", "\n\n", cleaned).strip()
    return cleaned if cleaned else None


def create_pet_fallback(user_input: str) -> str:
    _ = user_input
    return "我这次没接上模型服务，请稍后重试或检查上游连接。"


def elapsed_ms(started: float) -> int:
    return int((time.perf_counter() - started) * 1000)








