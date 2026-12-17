import io #  Provides tools to handle data in memory (like a virtual file)so the temporary image files don't have to be saved on the hard drive.
import fitz # legacy import name for PyMuPDF, used to create, read, and edit PDF documents.
import qrcode # Generates QR code images from text or URLs.

qr_url = (
    "https://etims.kra.go.ke/common/link/etims/receipt/indexEtimsReceiptData"
    "?Data=P051987654B00A9F3C218E7B44109"
)

qr_img = qrcode.make(qr_url)
qr_buffer = io.BytesIO()
qr_img.save(qr_buffer, format="PNG")
qr_bytes = qr_buffer.getvalue()

doc = fitz.open()
page = doc.new_page(width=595, height=842)  # Initializes a blank PDF document and adds a single standard A4 page (595 x 842)

lines = [
    ("TAX INVOICE (KRA eTIMS)", 72, 70, 16),
    ("Supplier: Rift Valley Logistics Ltd", 72, 110, 11),
    ("Seller KRA PIN: P051987654B", 72, 130, 11),
    ("Buyer: Safaricom PLC", 72, 165, 11),
    ("Buyer KRA PIN: P051123456A", 72, 185, 11),
    ("Invoice No: INV-2026-0042", 72, 225, 11),
    ("CU Invoice No: 0110567890000000421", 72, 245, 11),
    ("Invoice Date: 2026-12-17", 72, 265, 11),
    ("Due Date: 2027-02-15", 72, 285, 11),
    ("Description: Fiber Maintenance & Fleet Transport Services", 72, 330, 11),
    ("Total Amount: KES 450,000.00", 72, 370, 13),
    ("Scan QR Code to verify on KRA eTIMS Portal:", 72, 430, 10),
]

for text, x, y, size in lines:
    page.insert_text((x, y), text, fontsize=size)

qr_rect = fitz.Rect(72, 445, 222, 595)
page.insert_image(qr_rect, stream=qr_bytes)

output_path = "sample_etims_invoice.pdf"
doc.save(output_path)
doc.close()
print(f"Generated {output_path}")