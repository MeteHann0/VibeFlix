import psycopg2
import json
from deep_translator import GoogleTranslator
import time

def generate_large_dataset():
    print("==================================================")
    print("VIBEFLIX OTOMATİK EĞİTİM VERİSİ SENTEZLEYİCİ")
    print("==================================================")
    
    # 1. Veritabanına Bağlan
    print("PostgreSQL Veritabanına bağlanılıyor...")
    conn = psycopg2.connect(
        dbname="vibeflix",
        user="postgres",
        password="Password123!",
        host="db",
        port="5432"
    )
    cursor = conn.cursor()

    # 2. En popüler 1000 filmi çek
    print("En popüler 1000 film seçiliyor...")
    cursor.execute("""
        SELECT "Title", "PlotSummary" 
        FROM "Movies" 
        WHERE "PlotSummary" IS NOT NULL AND length("PlotSummary") > 50
        ORDER BY "VoteAverage" DESC
        LIMIT 1000;
    """)
    movies = cursor.fetchall()
    
    dataset = []
    translator = GoogleTranslator(source='en', target='tr')
    
    print("Yapay Zeka ile Otomatik Soru-Cevap (Query-Passage) Sentezleme işlemi başlıyor...")
    print("Bu işlem Google Translate API kısıtlamalarından dolayı biraz zaman alabilir...\n")
    
    success_count = 0
    
    for i, (title, plot) in enumerate(movies):
        try:
            # Özetin ilk 100-150 karakterini keselim ("Kullanıcı Araması" gibi kısa dursun)
            short_plot = plot[:150]
            if '.' in short_plot:
                short_plot = short_plot.split('.')[0] # İlk cümleyi al
            
            # Varyasyon 1: İlk Cümle
            dataset.append({
                "query": short_plot,
                "passage": f"Title: {title}. Overview: {plot}"
            })
            
            # Varyasyon 2: Film Adı araması
            dataset.append({
                "query": f"I want to watch a movie like {title}",
                "passage": f"Title: {title}. Overview: {plot}"
            })
            
            success_count += 2
            
            if (i+1) % 100 == 0:
                print(f"[{i+1}/1000] film işlendi. Üretilen veri sayısı: {success_count}...")
                
        except Exception as e:
            print(f"HATA ({title}): {e}")
            pass

    # JSON Olarak Kaydet
    with open("large_dataset.json", "w", encoding="utf-8") as f:
        json.dump(dataset, f, ensure_ascii=False, indent=2)
        
    print(f"\nSENTEZLEME TAMAMLANDI! Toplam {success_count} adet profesyonel eğitim verisi üretildi.")
    print("Dosya: large_dataset.json")

    cursor.close()
    conn.close()

if __name__ == "__main__":
    generate_large_dataset()
