import contextlib
import json
import os
from pathlib import Path
import sys

root = Path(__file__).resolve().parent
sys.path.insert(0, str(root / "packages"))
# Paddle's Windows native loader needs a path it can open via its narrow file API.
cache = Path(os.environ["LOCALAPPDATA"]) / "SMM2Tracker" / "paddle"
os.environ.setdefault("PADDLE_PDX_CACHE_HOME", str(cache))
os.environ.setdefault("PADDLE_PDX_MODEL_SOURCE", "BOS")
os.environ.setdefault("PADDLE_PDX_DISABLE_MODEL_SOURCE_CHECK", "True")
sys.stdin.reconfigure(encoding="utf-8")
sys.stdout.reconfigure(encoding="utf-8")
models = {}
model_names = {
    "eng": "en_PP-OCRv5_mobile_rec",
    "jpn": "PP-OCRv5_mobile_rec",
    "kor": "korean_PP-OCRv5_mobile_rec",
}

for line in sys.stdin:
    try:
        filename, languages = json.loads(line)
        results = []
        with contextlib.redirect_stdout(sys.stderr):
            from paddleocr import TextRecognition
            import cv2
            import numpy as np
            image = cv2.imdecode(np.fromfile(filename, dtype=np.uint8), cv2.IMREAD_COLOR)
            if image is None:
                raise ValueError("image_decode_failed")
            for language in languages:
                if language not in models:
                    models[language] = TextRecognition(model_name=model_names[language],
                                                       device="cpu", cpu_threads=2, enable_mkldnn=False)
                result = models[language].predict(input=image, batch_size=1)[0]
                results.append((result["rec_score"], result["rec_text"]))
        print(json.dumps({"text": max(results, default=(0, ""))[1]}, ensure_ascii=False), flush=True)
    except Exception as error:
        print(json.dumps({"error": str(error)}, ensure_ascii=False), flush=True)
