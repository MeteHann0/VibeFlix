import { useState } from 'react';
import { Search, Film, Sparkles, X } from 'lucide-react';
import './App.css';

function App() {
  const [query, setQuery] = useState('');
  const [movies, setMovies] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);
  const [searched, setSearched] = useState(false);
  const [lang, setLang] = useState('tr'); // Varsayılan dil Türkçe

  const handleSearch = async (e) => {
    e.preventDefault();
    if (!query.trim()) return;

    setLoading(true);
    setError(null);
    setSearched(true);

    try {
      // Docker Nginx Proxy üzerinden geçeceği için varsayılan olarak boş bırakıyoruz
      const baseUrl = import.meta.env.VITE_API_URL || '';
      
      const response = await fetch(`${baseUrl}/api/movies/search?query=${encodeURIComponent(query)}&limit=10&lang=${lang}`, {
        headers: {
          'Bypass-Tunnel-Reminder': 'true'
        }
      });
      if (!response.ok) throw new Error('Arama sırasında bir hata oluştu. Arka plandaki .NET sunucusunun açık olduğundan emin olun.');
      
      const data = await response.json();
      setMovies(data);
    } catch (err) {
      setError(err.message);
    } finally {
      setLoading(false);
    }
  };

  const handleInputChange = (e) => {
    const val = e.target.value;
    setQuery(val);
    if (!val.trim()) {
      setMovies([]);
      setSearched(false);
      setError(null);
    }
  };

  const clearSearch = () => {
    setQuery('');
    setMovies([]);
    setSearched(false);
    setError(null);
  };

  const toggleLanguage = () => {
    setLang(prev => prev === 'tr' ? 'en' : 'tr');
  };

  return (
    <div className="app-container">
      <header className="header">
        <h1 className="logo">
          <Film className="logo-icon" /> VibeFlix
        </h1>
        <button className="lang-toggle" onClick={toggleLanguage}>
          {lang === 'tr' ? '🇹🇷 Türkçe' : '🇬🇧 English'}
        </button>
      </header>

      <main className="main-content">
        <div className={`search-section ${searched ? 'searched' : 'initial'}`}>
          <h2 className="title">{lang === 'tr' ? 'Ne izlemek istiyorsun?' : 'What do you want to watch?'}</h2>
          <p className="subtitle">
            {lang === 'tr' ? (
              <>Film adını unut, sadece nasıl bir <b>hissiyat</b> aradığını yaz.</>
            ) : (
              <>Forget the movie title, just describe the <b>vibe</b> you are looking for.</>
            )}
          </p>
          
          <form className="search-box" onSubmit={handleSearch}>
            <div className="search-input-wrapper">
              <Search className="search-icon" />
              <input 
                type="text" 
                placeholder={lang === 'tr' ? 'Örn: Paralel evrenlerde geçen zihin bükücü bir bilimkurgu...' : 'Ex: A mind-bending sci-fi set in parallel universes...'}
                value={query}
                onChange={handleInputChange}
                onInput={handleInputChange}
                onKeyUp={(e) => {
                  if (!e.target.value.trim()) {
                    clearSearch();
                  }
                }}
                onCut={() => {
                  setTimeout(() => {
                    if (!query.trim()) clearSearch();
                  }, 50);
                }}
                autoFocus
              />
              {query && (
                <button 
                  type="button" 
                  className="clear-btn" 
                  onClick={clearSearch}
                  onPointerDown={(e) => {
                    e.preventDefault();
                    clearSearch();
                  }}
                  onTouchStart={(e) => {
                    e.preventDefault();
                    clearSearch();
                  }}
                  title={lang === 'tr' ? 'Temizle' : 'Clear'}
                >
                  <X size={18} />
                </button>
              )}
            </div>
            <button type="submit" disabled={loading}>
              {loading ? <Sparkles className="loading-icon" /> : (lang === 'tr' ? 'Keşfet' : 'Discover')}
            </button>
          </form>
        </div>

        {error && <div className="error">{error}</div>}

        {searched && (
          <div className="results-section">
            {!loading && movies.length === 0 && (
              <p className="no-results">
                {lang === 'tr' ? 'Aradığın hissiyatta bir yapım bulamadık. Lütfen başka bir şey dene.' : 'We could not find any titles matching that vibe. Please try something else.'}
              </p>
            )}

            <div className="movies-grid">
              {movies.map((movie) => (
                <div key={movie.id} className="movie-card">
                  {movie.posterPath ? (
                    <img 
                      src={`https://image.tmdb.org/t/p/w500${movie.posterPath}`} 
                      alt={movie.title} 
                      className="movie-poster" 
                    />
                  ) : (
                    <div className="movie-poster-placeholder"><Film size={48} /></div>
                  )}
                  <div className="movie-card-content">
                    <div className="movie-header-info">
                      <h3 className="movie-title">{movie.title}</h3>
                      <div className="movie-badges">
                        <span className="rating-badge">⭐ {movie.voteAverage?.toFixed(1) || 'N/A'}</span>
                        <span className="similarity-badge">🎯 %{movie.similarityScore?.toFixed(0)}</span>
                      </div>
                    </div>
                    <p className="movie-plot">{movie.plotSummary}</p>
                  </div>
                </div>
              ))}
            </div>
          </div>
        )}
      </main>
    </div>
  );
}

export default App;
