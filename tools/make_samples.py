# generates fake invoices for testing: a normal pdf with a text layer, a "scanned" version
# (image only, rotated, noisy, blurred) and expected.json with the correct values.
#
#   pip install reportlab pillow
#   python tools/make_samples.py
#
# output goes to samples/. uses a fixed seed so the files are the same every run.

import json
import random
from datetime import date
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont
from reportlab.lib.pagesizes import A4
from reportlab.pdfgen import canvas

OUT = Path(__file__).resolve().parent.parent / "samples"
COUNT = 10
SCAN_DPI = 200
PAGE_W, PAGE_H = A4  # points

VENDORS = [
    ("Northwind Supplies Ltd", "12 Harbour Road, Leeds LS1 4AB"),
    ("Blue Ridge Consulting", "450 Main Street, Denver, CO 80202"),
    ("Kessler Bürotechnik GmbH", "Industriestraße 7, 80331 München"),
    ("Atlas Cloud Services", "88 Market Street, San Francisco, CA 94105"),
    ("Greenleaf Office Co", "3 Mill Lane, Bristol BS1 5TT"),
    ("Vega Print & Design", "Rue de Lyon 21, 75012 Paris"),
]

ITEMS = [
    ("Printer paper A4, 500 sheets", Decimal("4.20")),
    ("Toner cartridge black", Decimal("62.90")),
    ("Consulting hours", Decimal("95.00")),
    ("Cloud server, monthly", Decimal("149.00")),
    ("Office chair", Decimal("189.50")),
    ("USB-C docking station", Decimal("129.99")),
    ("Business cards, 250 pcs", Decimal("35.00")),
    ("Software license, annual", Decimal("480.00")),
    ("Desk lamp LED", Decimal("27.45")),
    ("Network cable 5m", Decimal("6.80")),
]

CURRENCIES = ["EUR", "USD", "GBP"]
TAX_RATES = [Decimal("0.19"), Decimal("0.20"), Decimal("0.07"), Decimal("0.10")]
MONTHS = ["January", "February", "March", "April", "May", "June", "July",
          "August", "September", "October", "November", "December"]


def money(value: Decimal) -> str:
    return f"{value:,.2f}"


def format_date(d: date, style: int) -> str:
    # different formats on purpose, the extraction has to normalize them
    if style == 0:
        return d.isoformat()
    if style == 1:
        return d.strftime("%d.%m.%Y")
    return f"{MONTHS[d.month - 1]} {d.day}, {d.year}"


def make_invoice(n: int, rnd: random.Random) -> dict:
    vendor, address = VENDORS[n % len(VENDORS)]
    currency = CURRENCIES[n % len(CURRENCIES)]
    tax_rate = TAX_RATES[n % len(TAX_RATES)]
    issued = date(2026, rnd.randint(1, 11), rnd.randint(1, 28))

    lines = []
    for description, unit_price in rnd.sample(ITEMS, rnd.randint(2, 5)):
        qty = rnd.randint(1, 12)
        amount = (unit_price * qty).quantize(Decimal("0.01"))
        lines.append({"description": description, "quantity": qty,
                      "unit_price": str(unit_price), "amount": str(amount)})

    subtotal = sum(Decimal(l["amount"]) for l in lines)
    tax = (subtotal * tax_rate).quantize(Decimal("0.01"), rounding=ROUND_HALF_UP)

    return {
        "id": f"invoice-{n:02d}",
        "invoice_number": f"INV-2026-{rnd.randint(100, 999)}{n}",
        "date": issued.isoformat(),
        "date_text": format_date(issued, n % 3),
        "vendor": vendor,
        "vendor_address": address,
        "currency": currency,
        "tax_rate": str(tax_rate),
        "subtotal": str(subtotal),
        "tax": str(tax),
        "total": str(subtotal + tax),
        "line_items": lines,
    }


def layout(inv: dict) -> list[tuple]:
    # (x, y from top, text, size, bold, align) in points. both renderers use this.
    cur = inv["currency"]
    rate = int(Decimal(inv["tax_rate"]) * 100)
    ops = [
        (50, 60, inv["vendor"], 18, True, "left"),
        (50, 82, inv["vendor_address"], 10, False, "left"),
        (545, 60, "INVOICE", 22, True, "right"),
        (50, 140, f"Invoice No: {inv['invoice_number']}", 12, False, "left"),
        (50, 160, f"Date: {inv['date_text']}", 12, False, "left"),
        (50, 180, "Bill to: Example Customer AG, Hauptstrasse 1, Zurich", 12, False, "left"),
        (50, 230, "Description", 11, True, "left"),
        (330, 230, "Qty", 11, True, "right"),
        (440, 230, "Unit price", 11, True, "right"),
        (545, 230, "Amount", 11, True, "right"),
    ]
    y = 255
    for line in inv["line_items"]:
        ops += [
            (50, y, line["description"], 11, False, "left"),
            (330, y, str(line["quantity"]), 11, False, "right"),
            (440, y, money(Decimal(line["unit_price"])), 11, False, "right"),
            (545, y, money(Decimal(line["amount"])), 11, False, "right"),
        ]
        y += 20
    y += 20
    ops += [
        (440, y, "Subtotal:", 11, False, "right"),
        (545, y, f"{money(Decimal(inv['subtotal']))} {cur}", 11, False, "right"),
        (440, y + 20, f"Tax ({rate}%):", 11, False, "right"),
        (545, y + 20, f"{money(Decimal(inv['tax']))} {cur}", 11, False, "right"),
        (440, y + 45, "Total:", 13, True, "right"),
        (545, y + 45, f"{money(Decimal(inv['total']))} {cur}", 13, True, "right"),
        (50, y + 110, "Payment due within 30 days. Thank you for your business.", 10, False, "left"),
    ]
    return ops


def write_pdf(inv: dict, path: Path) -> None:
    c = canvas.Canvas(str(path), pagesize=A4)
    c.setTitle(inv["invoice_number"])
    for x, y, text, size, bold, align in layout(inv):
        c.setFont("Helvetica-Bold" if bold else "Helvetica", size)
        if align == "right":
            c.drawRightString(x, PAGE_H - y, text)
        else:
            c.drawString(x, PAGE_H - y, text)
    c.save()


def render_image(inv: dict) -> Image.Image:
    scale = SCAN_DPI / 72
    img = Image.new("L", (int(PAGE_W * scale), int(PAGE_H * scale)), 255)
    draw = ImageDraw.Draw(img)
    for x, y, text, size, bold, align in layout(inv):
        font = ImageFont.load_default(size=size * scale)
        anchor = "rs" if align == "right" else "ls"  # baseline, like reportlab
        draw.text((x * scale, y * scale), text, fill=0, font=font, anchor=anchor,
                  stroke_width=1 if bold else 0, stroke_fill=0)
    return img


def make_scan(img: Image.Image, rnd: random.Random) -> Image.Image:
    img = img.rotate(rnd.uniform(-2.5, 2.5), resample=Image.Resampling.BICUBIC, fillcolor=255)
    img = img.filter(ImageFilter.GaussianBlur(rnd.uniform(0.5, 1.1)))
    noise = Image.effect_noise(img.size, rnd.uniform(20, 40))
    img = Image.blend(img, noise, rnd.uniform(0.10, 0.20))
    # a few dark specks like dust on the scanner glass
    draw = ImageDraw.Draw(img)
    for _ in range(rnd.randint(30, 80)):
        x, y = rnd.randrange(img.width), rnd.randrange(img.height)
        r = rnd.randint(1, 3)
        draw.ellipse((x - r, y - r, x + r, y + r), fill=rnd.randint(40, 120))
    return img


def main() -> None:
    rnd = random.Random(42)
    OUT.mkdir(exist_ok=True)
    expected = []

    for n in range(1, COUNT + 1):
        inv = make_invoice(n, rnd)
        pdf_name = f"{inv['id']}.pdf"
        write_pdf(inv, OUT / pdf_name)

        scan = make_scan(render_image(inv), rnd)
        # half of the scans as image-only pdf, half as jpg, so both paths get used
        if n % 2:
            scan_name = f"{inv['id']}-scan.pdf"
            scan.save(OUT / scan_name, "PDF", resolution=SCAN_DPI, quality=70)
        else:
            scan_name = f"{inv['id']}-scan.jpg"
            scan.save(OUT / scan_name, "JPEG", quality=70, dpi=(SCAN_DPI, SCAN_DPI))

        inv["files"] = {"pdf": pdf_name, "scan": scan_name}
        del inv["vendor_address"], inv["tax_rate"]
        expected.append(inv)
        print(f"{pdf_name}, {scan_name}")

    (OUT / "expected.json").write_text(json.dumps(expected, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
