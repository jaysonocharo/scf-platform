from fastapi import FastAPI, File, HTTPException, UploadFile

from etims_extractor import extract_etims_invoice

app = FastAPI(title="SCF Verification & ML Service")

MAX_PDF_BYTES = 10 * 1024 * 1024  # 10 MB


@app.get("/health")
def health_check():
    return {"status": "ok", "service": "scf-ml"}


@app.post("/api/v1/etims/extract")
async def extract_etims(file: UploadFile = File(...)):
    if not file.filename or not file.filename.lower().endswith(".pdf"):
        raise HTTPException(status_code=400, detail="Only PDF files are accepted.")

    pdf_bytes = await file.read()
    if not pdf_bytes:
        raise HTTPException(status_code=400, detail="Uploaded PDF file is empty.")
    if len(pdf_bytes) > MAX_PDF_BYTES:
        raise HTTPException(status_code=413, detail="PDF file exceeds the 10 MB limit.")

    try:
        return extract_etims_invoice(pdf_bytes)
    except ValueError as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc