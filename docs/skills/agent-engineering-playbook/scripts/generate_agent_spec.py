#!/usr/bin/env python3
"""
生成 Agent 设计规格草案（Markdown）。

CLI:
python scripts/generate_agent_spec.py \
  --agent-name <name> \
  --mode <single|multi> \
  --tools <csv> \
  --output <path>
"""

from __future__ import annotations

import argparse
from pathlib import Path


def parse_tools(tools_csv: str) -> list[str]:
    if not tools_csv.strip():
        return []
    items = []
    for raw in tools_csv.split(","):
        item = raw.strip()
        if item:
            items.append(item)
    # 去重并保持顺序
    deduped: list[str] = []
    seen: set[str] = set()
    for item in items:
        if item not in seen:
            seen.add(item)
            deduped.append(item)
    return deduped


def render_tools_section(tools: list[str]) -> str:
    if not tools:
        return (
            "- 当前未声明外部工具。\n"
            "- 若后续新增工具，请补充：输入 schema、超时、重试、幂等性、降级策略。"
        )

    rows = []
    for name in tools:
        rows.append(
            f"| `{name}` | `[待补充]` | `[待补充]` | `[待补充]` | `[待补充]` |"
        )

    table = "\n".join(rows)
    return (
        "| 工具名 | 输入约束 | 输出约束 | 超时/重试 | 降级策略 |\n"
        "|---|---|---|---|---|\n"
        f"{table}"
    )


def render_markdown(agent_name: str, mode: str, tools: list[str]) -> str:
    mode_text = "单 Agent" if mode == "single" else "多 Agent"
    tools_text = "、".join(f"`{t}`" for t in tools) if tools else "无"
    return f"""# Agent 设计规格草案：{agent_name}

## 目标
- Agent 名称：`{agent_name}`
- 架构模式：{mode_text}（`{mode}`）
- 目标用户：[待补充]
- 关键任务：[待补充]
- 成功指标（可量化）：[待补充]
- 非目标：[待补充]

## 输入输出契约
- 输入字段：[待补充]
- 输入边界（长度/格式/权限）：[待补充]
- 输出字段：[待补充]
- 输出结构（建议 JSON Schema）：[待补充]
- 错误输出格式（error_code/error_message）：[待补充]

## 工具契约
- 工具清单：{tools_text}
{render_tools_section(tools)}

## 状态模型
- 短期上下文（单轮/窗口）：[待补充]
- 会话记忆（跨轮）：[待补充]
- 长期记忆（持久化）：[待补充]
- 状态写入时机：[待补充]
- 清理策略（TTL/归档/脱敏）：[待补充]

## 失败处理
- 失败分类：模型失败 / 工具失败 / 协议失败 / 超时失败
- 重试策略（次数、退避）：[待补充]
- 回退策略（降级回复、禁用工具、人工接管）：[待补充]
- 观测字段（request_id/tool_name/latency_ms/status）：[待补充]

## 评测计划
- 离线评测集来源：[待补充]
- 核心指标：任务成功率、工具调用正确率、平均延迟、错误率
- 基线对比：[待补充]
- 回归用例列表：[待补充]

## 上线检查
- 灰度范围：[待补充]
- 放量条件：[待补充]
- 回滚条件：[待补充]
- 发布后观察窗口：[待补充]
"""


def main() -> int:
    parser = argparse.ArgumentParser(description="生成 Agent 设计规格草案（Markdown）")
    parser.add_argument("--agent-name", required=True, help="Agent 名称")
    parser.add_argument(
        "--mode",
        required=True,
        choices=("single", "multi"),
        help="架构模式：single 或 multi",
    )
    parser.add_argument(
        "--tools",
        required=True,
        help="工具列表，逗号分隔。例如: get_time,list_top_processes",
    )
    parser.add_argument("--output", required=True, help="输出 Markdown 文件路径")
    args = parser.parse_args()

    output_path = Path(args.output).expanduser().resolve()
    output_path.parent.mkdir(parents=True, exist_ok=True)

    tools = parse_tools(args.tools)
    content = render_markdown(args.agent_name.strip(), args.mode, tools)
    output_path.write_text(content, encoding="utf-8")

    print(f"[OK] 已生成规格草案: {output_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
