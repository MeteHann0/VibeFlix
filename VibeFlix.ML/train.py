import json
import os
import torch
from sentence_transformers import SentenceTransformer, InputExample, losses
from torch.utils.data import DataLoader

def train_model():
    print("==================================================")
    print("VIBEFLIX YAPAY ZEKA EĞİTİM MERKEZİ (FINE-TUNING)")
    print("==================================================")
    
    base_model_name = 'intfloat/multilingual-e5-base'
    model_save_path = './Metehan-Vibe-Model-v1'

    print(f"Temel model [{base_model_name}] yükleniyor...")
    model = SentenceTransformer(base_model_name)
    model.max_seq_length = 128

    print("Eğitim verileri (dataset.json) okunuyor...")
    train_examples = []
    
    dataset_file = 'dataset.json'
    if not os.path.exists(dataset_file):
        print(f"HATA: {dataset_file} dosyası bulunamadı!")
        return

    with open(dataset_file, 'r', encoding='utf-8') as f:
        data = json.load(f)
        for item in data:
            query = f"query: {item['query']}"
            passage = f"passage: {item['passage']}"
            train_examples.append(InputExample(texts=[query, passage]))
    
    print(f"Toplam {len(train_examples)} adet özel eğitim verisi hafızaya alındı.")

    train_dataloader = DataLoader(train_examples, shuffle=True, batch_size=8)
    train_dataloader.collate_fn = model.smart_batching_collate

    # MultipleNegativesRankingLoss: Anlamsal arama (Semantic Search) uzayını bozmadan
    # pozitif eşleşmeleri yaklaştırır, batch içindeki diğer filmleri negatif örnek olarak uzaklaştırır.
    train_loss = losses.MultipleNegativesRankingLoss(model=model)
    optimizer = torch.optim.AdamW(model.parameters(), lr=2e-5)

    print("Eğitim başlıyor... (PyTorch + MultipleNegativesRankingLoss devrede)")
    model.train()
    epochs = 3
    for epoch in range(epochs):
        total_loss = 0.0
        for features, labels in train_dataloader:
            features = [{k: v.to(model.device) if isinstance(v, torch.Tensor) else v for k, v in f.items()} for f in features]
            if isinstance(labels, torch.Tensor):
                labels = labels.to(model.device)
            optimizer.zero_grad()
            loss_value = train_loss(features, labels)
            loss_value.backward()
            torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
            optimizer.step()
            total_loss += loss_value.item()
        print(f"Epoch {epoch + 1}/{epochs} tamamlandı - Ortalama Kayıp (Loss): {total_loss / len(train_dataloader):.4f}")

    model.eval()
    print("Eğitim başarıyla tamamlandı!")
    model.save(model_save_path)
    print(f"YENİ YAPAY ZEKA MODELİNİZ KAYDEDİLDİ: {model_save_path}")

if __name__ == "__main__":
    train_model()
