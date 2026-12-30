#!/usr/bin/env python3
"""Hareketli duvar kağıdı seçkisini Coverr'dan hazırlar. Her gün GitHub Actions'ta çalışır; anahtar COVERR_KEY gizli değişkenindedir.
Kullanım: python3 araclar/video_secki.py ÇIKTI.json"""
import datetime, json, os, re, sys, time, urllib.error, urllib.parse, urllib.request

API = "https://api.coverr.co/videos"
# Şehir manzarası ağırlıklı: (aranan söz, başlıkta ya da etikette geçmesi gereken kelimeler)
CITY = r"\b(city|cityscape|skyline|skyscraper|downtown|metropolis|megapolis|urban|manhattan|new york|tokyo|istanbul|dubai|london|paris|hong kong|singapore|shanghai|bridge)"
WANT = {
    "sehir": [("city skyline", CITY), ("cityscape", CITY), ("aerial city", CITY), ("city timelapse", CITY), ("skyscrapers", CITY)],
    "sehirgece": [("city night", r"\b(night|lights|neon)"), ("night skyline", r"\b(night|lights|neon)"), ("night traffic timelapse", r"\b(night|lights|traffic)")],
    "sehiraksam": [("city sunset", r"\b(sunset|dusk|twilight|sunrise|golden)")],
    "doga": [("forest aerial", r"\b(forest|tree|wood|nature)"), ("mountains", r"\bmountain"), ("waterfall", r"\bwaterfall"), ("river nature", r"\b(river|stream|lake)")],
    "deniz": [("ocean waves", r"\b(ocean|sea|wave|beach|coast)"), ("underwater", r"\b(underwater|fish|reef|jellyfish)")],
    "gokyuzu": [("clouds timelapse", r"\b(cloud|sky)"), ("sunset sky", r"\b(sunset|sky|sunrise)")],
    "uzay": [("space stars", r"\b(space|star|galaxy|milky|planet|earth|aurora|nebula)"), ("milky way", r"\b(star|galaxy|milky|aurora)")],
    "yagmur": [("rain window", r"\brain"), ("snow falling", r"\bsnow")],
    "ates": [("fireplace", r"\b(fire|flame|candle)")],
    "soyut": [("abstract background", r"\b(abstract|particle|ink|liquid|gradient|smoke)")],
}
# Şehir aramalarında yerin de gerçekten şehir olması gerekir.
ALSO = {"sehirgece": CITY + r"|\b(street|traffic|highway|building)", "sehiraksam": CITY}
SKIP = re.compile(r"\b(man|men|woman|women|girl|boy|guy|lady|people|person|couple|family|friends?|kids?|child|children|baby|model|portrait|worker|team|office|meeting|laptop|phone|dancing|yoga|cooking|food|protest|war|police|military|green screen|logo|mockup)\b", re.I)
MOST = 60


def ask(query, sort):
    url = API + "?" + urllib.parse.urlencode({"query": query, "page_size": 50, "page": 0, "sort": sort, "urls": "true", "filter": "is_vertical:false,is_premium:false,is_ai_generated:false"})
    req = urllib.request.Request(url, headers={"x-api-key": os.environ["COVERR_KEY"], "Accept": "application/json", "User-Agent": "Kiyi-secki"})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.load(r).get("hits", [])


def text(v):
    tags = v.get("tags") or []
    return " ".join([str(v.get("title") or ""), str(v.get("description") or "")] + [t if isinstance(t, str) else str(t.get("name", "")) for t in tags])


def fits(v):
    w, h, sec = v.get("max_width") or 0, v.get("max_height") or 0, float(v.get("duration") or 0)
    if v.get("is_vertical") or v.get("is_premium") or v.get("is_ai_generated") or w < 1920 or h < 900 or not 1.3 < w / h < 2.6 or not 5 <= sec <= 90:
        return False
    u = v.get("urls") or {}
    return bool(u.get("mp4") and (v.get("thumbnail") or v.get("poster"))) and not SKIP.search(text(v))


def main(out):
    items, info, bad = {}, {}, 0
    for cat, searches in WANT.items():
        found = 0
        for query, must in searches:
            for sort in ("popular", "date"):
                try:
                    hits = ask(query, sort)
                except (urllib.error.URLError, ValueError, TimeoutError) as e:
                    code = getattr(e, "code", type(e).__name__)
                    print(f"{query}/{sort}: {code}", file=sys.stderr)
                    if code in (401, 403):
                        sys.exit("Coverr anahtarı kabul edilmedi.")
                    info[f"{query}/{sort}"] = str(code); bad += 1
                    continue
                kept = 0
                for v in hits:
                    t = text(v)
                    if found >= MOST or not fits(v) or not re.search(must, t, re.I) or cat in ALSO and not re.search(ALSO[cat], t, re.I):
                        continue
                    key = "cv-" + re.sub(r"[^A-Za-z0-9]", "", str(v["id"]))
                    if key in items:
                        if cat not in items[key]["k"]:
                            items[key]["k"].append(cat); found += 1
                        continue
                    slug = v.get("slug")
                    items[key] = {"id": key, "ad": str(v.get("title") or "").strip(), "sn": round(float(v["duration"])), "k": [cat], "kucuk": v.get("thumbnail") or v["poster"],
                                  "url": v["urls"]["mp4"], "sayfa": f"https://coverr.co/videos/{slug}" if slug else "https://coverr.co", "kaynak": "Coverr"}
                    kept += 1; found += 1
                info[f"{query}/{sort}"] = f"{len(hits)}>{kept}"
                time.sleep(1)
    # Kaynak aksarsa eldeki iyi liste korunur.
    if len(items) < 20:
        sys.exit(f"Yalnızca {len(items)} video bulundu, seçki değiştirilmedi. {info}")
    with open(out, "w", encoding="utf-8") as f:
        json.dump({"guncel": datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="minutes"), "bilgi": info, "videolar": list(items.values())}, f, ensure_ascii=False, indent=0)
    print(len(items), "video", info)


if __name__ == "__main__":
    main(sys.argv[1])
