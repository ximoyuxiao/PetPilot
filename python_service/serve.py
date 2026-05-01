from __future__ import annotations

import argparse
import os
from pathlib import Path

import uvicorn


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run PetPilot Python AI service.")
    parser.add_argument("--config", dest="config_path", default="", help="Path to yaml config file.")
    parser.add_argument("--host", default="127.0.0.1", help="Server host.")
    parser.add_argument("--port", type=int, default=8765, help="Server port.")
    parser.add_argument("--reload", action="store_true", help="Enable uvicorn reload mode.")
    return parser.parse_args()


def main() -> None:
    args = parse_args()

    if args.config_path:
        config_path = Path(args.config_path).expanduser()
        if not config_path.is_file():
            raise SystemExit(f"Config file not found: {config_path}")
        os.environ["PETPILOT_CONFIG_FILE"] = str(config_path.resolve())

    uvicorn.run("app:app", host=args.host, port=args.port, reload=args.reload)


if __name__ == "__main__":
    main()
