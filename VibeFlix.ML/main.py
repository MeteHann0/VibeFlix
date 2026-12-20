from fastapi import FastAPI
from pydantic import BaseModel
from sentence_transformers import SentenceTransformer
import os
import json
import urllib.parse
import urllib.request

app = FastAPI(
    title="VibeFlix ML Service", 
    description="Generates vector embeddings for movies and user search queries."
)

# JÜRİ VE OKUL PROJESİ İÇİN KENDİ EĞİTTİĞİMİZ MODELİ KULLANIYORUZ
custom_model_path = './Metehan-Vibe-Model-v1'

if os.path.exists(custom_model_path):
    print(f"Loading Custom Fine-Tuned Model: {custom_model_path} ...")
    model = SentenceTransformer(custom_model_path)
else:
    print("Loading Advanced Multilingual-E5 model (this may take a few minutes to download)...")
    model = SentenceTransformer('intfloat/multilingual-e5-base')

model.max_seq_length = 160
print("Model loaded successfully!")

class TextRequest(BaseModel):
    text: str

class EmbeddingResponse(BaseModel):
    embedding: list[float]

class BatchTextRequest(BaseModel):
    texts: list[str]

class BatchEmbeddingResponse(BaseModel):
    embeddings: list[list[float]]

def translate_free(text: str, target_lang: str = "tr") -> str:
    if not text or not text.strip():
        return text
    try:
        url = f"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={target_lang}&dt=t&q={urllib.parse.quote(text)}"
        req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(req, timeout=6) as response:
            resp = json.loads(response.read().decode("utf-8"))
        translated = "".join([s[0] for s in resp[0] if s and s[0]])
        if translated:
            return translated
    except Exception as e:
        print(f"Translation error: {e}")
    return text

@app.post("/embed", response_model=EmbeddingResponse)
async def generate_embedding(request: TextRequest):
    text_to_embed = request.text
    
    # Kullanıcı aramalarında (query:) iki yönlü anlamsal köprü (Cross-Lingual Query Expansion):
    if text_to_embed.startswith("query: "):
        raw_query = text_to_embed[7:]
        try:
            translated = translate_free(raw_query, target_lang="en")
            if translated and translated.strip().lower() != raw_query.strip().lower():
                text_to_embed = f"query: {raw_query} ({translated})"
                print(f"Çapraz Dil Genişletmesi: '{raw_query}' -> '{text_to_embed}'")
        except Exception:
            pass

    vector = model.encode(text_to_embed).tolist()
    return {"embedding": vector}

@app.post("/embed-batch", response_model=BatchEmbeddingResponse)
async def generate_embeddings_batch(request: BatchTextRequest):
    vectors = model.encode(request.texts, batch_size=64, show_progress_bar=False).tolist()
    return {"embeddings": vectors}

class TranslateRequest(BaseModel):
    text: str

class TranslateResponse(BaseModel):
    translated_text: str

@app.post("/translate", response_model=TranslateResponse)
async def translate_to_turkish(request: TranslateRequest):
    tr_text = translate_free(request.text, target_lang="tr")
    return {"translated_text": tr_text or request.text}
