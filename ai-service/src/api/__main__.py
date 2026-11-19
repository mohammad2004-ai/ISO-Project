"""Module entrypoint for running ZU-AuditIntel FastAPI service (`python -m src.api`)."""

from src.api.server import main


if __name__ == "__main__":
    raise SystemExit(main())

