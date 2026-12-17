FROM python:3.12-slim
WORKDIR /app

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    ZU_API_HOST=0.0.0.0 \
    ZU_API_PORT=8001 \
    ZU_DB_PATH=/app/data/zu_audit.db \
    ZU_ENABLE_CLOUD_API=false

COPY requirements.txt pyproject.toml setup.py README.md ./
RUN pip install --no-cache-dir -r requirements.txt

COPY config/ config/
COPY data_definitions/ data_definitions/
COPY src/ src/
RUN pip install --no-cache-dir -e . --no-deps && mkdir -p /app/data

EXPOSE 8001
CMD ["python", "-m", "src.api", "--host", "0.0.0.0", "--port", "8001"]
