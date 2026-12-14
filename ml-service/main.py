from fastapi import FastAPI

app = FastAPI(title="SCF Verification & ML Service")


@app.get("/health")
def health_check():
    return {"status": "ok", "service": "scf-ml"}