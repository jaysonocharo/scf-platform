import hashlib
import re # For regular expressions to find invoice numbers, dates, and amounts.
from urllib.parse import parse_qs, urlparse # parses the URL inside the QR code.

import cv2 # (OpenCV) + numpy =>  Converts the rendered PDF pages into image arrays so OpenCV can detect and read QR codes.
import fitz  # (PyMuPDF) => Opens the PDF from memory and renders its pages as images or raw text.
import numpy as np 

KRA_PIN_REGEX = re.compile(r"\b([AP]\d{9}[A-Z])\b", re.IGNORECASE)
ALLOWED_KRA_DOMAINS = ("etims.kra.go.ke", "etims-sbx.kra.go.ke", "itax.kra.go.ke")


def _render_page_to_bgr(page: fitz.Page, zoom: float = 2.5) -> np.ndarray:
    pix = page.get_pixmap(matrix=fitz.Matrix(zoom, zoom), alpha=False)
    img = np.frombuffer(pix.samples, dtype=np.uint8).reshape(pix.height, pix.width, pix.n)
    if pix.n == 3:
        return cv2.cvtColor(img, cv2.COLOR_RGB2BGR)
    return cv2.cvtColor(img, cv2.COLOR_GRAY2BGR)
    """ It loops through every page of the PDF and 
    converts it into an image at 2.5x zoom (and 3.5x zoom if 
    the first pass fails, in case the QR code is small or blurry)."""
    


def _decode_qr_from_pdf(doc: fitz.Document) -> str | None:
    detector = cv2.QRCodeDetector()
    for page in doc:
        for zoom in (2.5, 3.5):
            img_bgr = _render_page_to_bgr(page, zoom=zoom)
            data, _, _ = detector.detectAndDecode(img_bgr)
            if data:
                return data.strip()
    return None
    """OpenCV’s QRCodeDetector then scans the image and returns the hidden URL string."""


def _parse_etims_qr_url(qr_text: str) -> dict:
    parsed = urlparse(qr_text)
    host = (parsed.hostname or "").lower()
    is_kra_domain = any(host == d or host.endswith(f".{d}") for d in ALLOWED_KRA_DOMAINS)

    # Extracts the ?data=... query parameter from the KRA URL
    query_params = {k.lower(): v[0] for k, v in parse_qs(parsed.query).items() if v}
    raw_data = query_params.get("data", "").strip()

    qr_seller_pin = None
    branch_id = None
    receipt_signature = None

    if len(raw_data) >= 13 and KRA_PIN_REGEX.fullmatch(raw_data[:11]):
        qr_seller_pin = raw_data[:11].upper()
        branch_id = raw_data[11:13]
        receipt_signature = raw_data[13:] or None

    return {
        "qr_raw": qr_text,
        "qr_valid": bool(is_kra_domain and parsed.scheme in ("http", "https")),
        "qr_host": host or None,
        "qr_seller_pin": qr_seller_pin,
        "qr_branch_id": branch_id,
        "qr_receipt_signature": receipt_signature,
    }


def _match_first(pattern: str, text: str) -> str | None:
    match = re.search(pattern, text, re.IGNORECASE)
    return match.group(1).strip() if match else None


def _extract_invoice_fields(full_text: str) -> dict:
    # Reads the human-readable text on the PDF using Regular Expressions
    invoice_number = _match_first(
        r"(?:Invoice\s*(?:No|Number|#)\s*[:\-]?\s*)([A-Z0-9\-\/]+)", full_text
    )
    cu_invoice_number = _match_first(
        r"(?:CU\s*Invoice\s*(?:No|Number)\s*[:\-]?\s*)([A-Z0-9\-\/]+)", full_text
    )
    seller_pin = _match_first(
        r"(?:Seller|Supplier|Vendor)\s*(?:KRA\s*)?PIN\s*[:\-]?\s*([AP]\d{9}[A-Z])",
        full_text,
    )
    buyer_pin = _match_first(
        r"(?:Buyer|Customer|Client)\s*(?:KRA\s*)?PIN\s*[:\-]?\s*([AP]\d{9}[A-Z])",
        full_text,
    )
    issue_date = _match_first(
        r"(?:Invoice\s*Date|Issue\s*Date|Date)\s*[:\-]?\s*(\d{4}-\d{2}-\d{2}|\d{2}/\d{2}/\d{4})",
        full_text,
    )
    due_date = _match_first(
        r"(?:Due\s*Date|Payment\s*Due)\s*[:\-]?\s*(\d{4}-\d{2}-\d{2}|\d{2}/\d{2}/\d{4})",
        full_text,
    )
    raw_amount = _match_first(
        r"(?:Total\s*Amount|Grand\s*Total|Invoice\s*Total)\s*[:\-]?\s*(?:KES|KShs?\.?)?\s*([\d,]+\.\d{2}|\d[\d,]*)",
        full_text,
    )

    total_amount = float(raw_amount.replace(",", "")) if raw_amount else None

    return {
        "invoice_number": invoice_number,
        "cu_invoice_number": cu_invoice_number,
        "seller_pin": seller_pin.upper() if seller_pin else None,
        "buyer_pin": buyer_pin.upper() if buyer_pin else None,
        "issue_date": issue_date,
        "due_date": due_date,
        "total_amount": total_amount,
        "currency": "KES",
    }


def extract_etims_invoice(pdf_bytes: bytes) -> dict:
    # Main Function (Ties everything together and runs integrity checks.)

    # Generates a SHA-256 hash of the PDF file so your system can uniquely 
    # identify the exact file and prevent duplicate uploads.
    file_sha256 = hashlib.sha256(pdf_bytes).hexdigest()

    try:
        doc = fitz.open(stream=pdf_bytes, filetype="pdf")
    except Exception as exc:
        raise ValueError(f"Invalid or corrupted PDF file: {exc}") from exc

    try:
        if len(doc) == 0:
            raise ValueError("PDF file contains no pages.")

        full_text = "\n".join(page.get_text("text") for page in doc)
        qr_text = _decode_qr_from_pdf(doc)
    finally:
        doc.close()

    # Pulls both the plain text and the QR code data.
    fields = _extract_invoice_fields(full_text)
    qr_info = (
        _parse_etims_qr_url(qr_text)
        if qr_text
        else {
            "qr_raw": None,
            "qr_valid": False,
            "qr_host": None,
            "qr_seller_pin": None,
            "qr_branch_id": None,
            "qr_receipt_signature": None,
        }
    )

    # Prefer QR-embedded seller PIN if text extraction missed it
    seller_pin = fields["seller_pin"] or qr_info["qr_seller_pin"]
    pin_mismatch = bool(
        fields["seller_pin"]
        and qr_info["qr_seller_pin"]
        and fields["seller_pin"] != qr_info["qr_seller_pin"] # checks if the seller PIN matches on both
    )

    return {
        "file_sha256": file_sha256,
        "qr_found": qr_text is not None,
        **qr_info,
        "invoice_number": fields["invoice_number"],
        "cu_invoice_number": fields["cu_invoice_number"],
        "seller_pin": seller_pin,
        "buyer_pin": fields["buyer_pin"],
        "issue_date": fields["issue_date"],
        "due_date": fields["due_date"],
        "total_amount": fields["total_amount"],
        "currency": fields["currency"],
        "seller_pin_mismatch": pin_mismatch,
    }