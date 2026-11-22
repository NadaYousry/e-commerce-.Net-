import { useCallback, useEffect, useState } from 'react'
import { toQueryString } from '../api'
import ProductCard, { ProductCardSkeleton } from '../components/ProductCard'
import { EmptyState, ErrorState } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { useToast } from '../components/ui/Toast'
import { STORE_TAGLINE } from '../config'
import { useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

const SORT_OPTIONS = [
  { value: 'newest', label: 'Newest' },
  { value: 'priceAsc', label: 'Price: low to high' },
  { value: 'priceDesc', label: 'Price: high to low' },
  { value: 'name', label: 'Name A–Z' },
]

// The URL query string is the single source of truth for filters, so filtered views can be
// bookmarked/shared and the browser Back button works.
function readFilters(search) {
  const params = new URLSearchParams(search)
  return {
    search: params.get('search') ?? '',
    categoryId: params.get('categoryId') ?? '',
    minPrice: params.get('minPrice') ?? '',
    maxPrice: params.get('maxPrice') ?? '',
    inStock: params.get('inStock') === 'true',
    onSale: params.get('onSale') === 'true',
    sort: params.get('sort') ?? 'newest',
  }
}

function hasActiveFilters(filters) {
  return Boolean(filters.search || filters.categoryId || filters.minPrice || filters.maxPrice || filters.inStock || filters.onSale)
}

function HomePage() {
  const { addToCart } = useStore()
  const toast = useToast()
  const { search, navigate } = useRouter()
  const filters = readFilters(search)

  // All filtering happens on the backend: the URL's filters are passed straight to the API.
  const productsQuery = useApiQuery(`/api/products${toQueryString(filters)}`)
  const categories = useApiQuery('/api/categories').data ?? []
  const products = productsQuery.data ?? null
  const loadError = productsQuery.error
  const error = loadError
    ? loadError.status === 400
      ? Object.values(loadError.fieldErrors ?? {}).join(' ') || loadError.message
      : 'We couldn’t load products. Please check your connection and try again.'
    : ''

  const [filtersOpen, setFiltersOpen] = useState(false)

  // Inputs keep their own state while typing; they're pushed to the URL after a pause / on blur.
  const [searchText, setSearchText] = useState(filters.search)
  const [priceInputs, setPriceInputs] = useState({ min: filters.minPrice, max: filters.maxPrice })

  // When the URL changes from outside (Back button, "Clear all"), reset the inputs to match.
  // Adjusting state during render like this is React's recommended alternative to a syncing effect.
  const [lastUrlInputs, setLastUrlInputs] = useState(`${filters.search}|${filters.minPrice}|${filters.maxPrice}`)
  const urlInputs = `${filters.search}|${filters.minPrice}|${filters.maxPrice}`
  if (urlInputs !== lastUrlInputs) {
    setLastUrlInputs(urlInputs)
    setSearchText(filters.search)
    setPriceInputs({ min: filters.minPrice, max: filters.maxPrice })
  }

  const updateFilters = useCallback((changes) => {
    const next = { ...readFilters(search), ...changes }
    navigate(`/${toQueryString({ ...next, sort: next.sort === 'newest' ? '' : next.sort })}`, { replace: true })
  }, [search, navigate])

  function clearFilters() {
    navigate('/', { replace: true })
  }

  // Debounced search: wait 300 ms after the last keystroke before updating the URL (and fetching).
  useEffect(() => {
    const term = searchText.trim()
    if (term === filters.search) {
      return undefined
    }
    const timer = setTimeout(() => updateFilters({ search: term }), 300)
    return () => clearTimeout(timer)
  }, [searchText, filters.search, updateFilters])

  function applyPrice() {
    if (priceInputs.min !== filters.minPrice || priceInputs.max !== filters.maxPrice) {
      updateFilters({ minPrice: priceInputs.min.trim(), maxPrice: priceInputs.max.trim() })
    }
  }

  async function handleAdd(product) {
    try {
      const updated = await addToCart(product)
      // A notice means the server capped the quantity at the available stock.
      if (updated.notices.length > 0) {
        updated.notices.forEach((notice) => toast.info(notice))
      } else {
        toast.success(`${product.name} added to your cart.`)
      }
    } catch (error) {
      toast.error(error.message)
    }
  }

  const active = hasActiveFilters(filters)
  const selectedCategory = categories.find((category) => String(category.id) === filters.categoryId)

  return (
    <div className="page">
      {!active && (
        <section className="hero">
          <span className="eyebrow">New season edit</span>
          <h1>Objects for everyday living.</h1>
          <p>{STORE_TAGLINE}. Considered pieces for the home, the desk and the weekend away.</p>
        </section>
      )}

      <div className="catalog-toolbar">
        <label className="input-with-icon">
          <span className="sr-only">Search products</span>
          <Icon name="search" size={18} />
          <input
            className="input"
            type="search"
            placeholder="Search products"
            value={searchText}
            maxLength={100}
            onChange={(event) => setSearchText(event.target.value)}
          />
        </label>
        <label>
          <span className="sr-only">Sort by</span>
          <select className="input" value={filters.sort} onChange={(event) => updateFilters({ sort: event.target.value })}>
            {SORT_OPTIONS.map((option) => <option key={option.value} value={option.value}>{option.label}</option>)}
          </select>
        </label>
        <button
          type="button"
          className="btn btn-secondary filters-toggle"
          aria-expanded={filtersOpen}
          aria-controls="filters-panel"
          onClick={() => setFiltersOpen((open) => !open)}
        >
          <Icon name="sliders" size={16} /> Filters
        </button>
      </div>

      <div className="chip-list" role="group" aria-label="Categories">
        <button type="button" className="chip" aria-pressed={!filters.categoryId} onClick={() => updateFilters({ categoryId: '' })}>
          All
        </button>
        {categories.filter((category) => category.productCount > 0).map((category) => (
          <button
            key={category.id}
            type="button"
            className="chip"
            aria-pressed={String(category.id) === filters.categoryId}
            onClick={() => updateFilters({ categoryId: String(category.id) })}
          >
            {category.name} <small>{category.productCount}</small>
          </button>
        ))}
      </div>

      <div className="catalog-layout">
        <aside id="filters-panel" className={filtersOpen ? 'filters-panel is-open' : 'filters-panel'} aria-label="Filters">
          <div className="filter-group">
            <h4>Price (EGP)</h4>
            <form
              className="price-range"
              onSubmit={(event) => {
                event.preventDefault()
                applyPrice()
              }}
            >
              <label>
                <span className="sr-only">Minimum price</span>
                <input className="input" inputMode="decimal" placeholder="Min" value={priceInputs.min} onBlur={applyPrice}
                  onChange={(event) => setPriceInputs((current) => ({ ...current, min: event.target.value }))} />
              </label>
              <span className="subtle">–</span>
              <label>
                <span className="sr-only">Maximum price</span>
                <input className="input" inputMode="decimal" placeholder="Max" value={priceInputs.max} onBlur={applyPrice}
                  onChange={(event) => setPriceInputs((current) => ({ ...current, max: event.target.value }))} />
              </label>
              <button type="submit" className="sr-only">Apply price range</button>
            </form>
          </div>

          <div className="filter-group">
            <h4>Availability</h4>
            <label className="checkbox-row">
              <input type="checkbox" checked={filters.inStock} onChange={(event) => updateFilters({ inStock: event.target.checked })} />
              In stock only
            </label>
            <label className="checkbox-row">
              <input type="checkbox" checked={filters.onSale} onChange={(event) => updateFilters({ onSale: event.target.checked })} />
              On sale
            </label>
          </div>

          <button type="button" className="btn btn-ghost btn-sm" onClick={clearFilters} disabled={!active}>
            <Icon name="x" size={15} /> Clear all filters
          </button>
        </aside>

        <section aria-live="polite" aria-busy={productsQuery.loading}>
          <div className="results-bar">
            <span>
              {productsQuery.loading
                ? 'Loading products…'
                : `${products?.length ?? 0} ${products?.length === 1 ? 'product' : 'products'}${selectedCategory ? ` in ${selectedCategory.name}` : ''}${filters.search ? ` for “${filters.search}”` : ''}`}
            </span>
            {active && <button type="button" className="link" onClick={clearFilters}>Clear all</button>}
          </div>

          {error ? (
            <ErrorState title="Products unavailable" message={error} onRetry={productsQuery.reload} />
          ) : products === null ? (
            <div className="product-grid">
              {Array.from({ length: 8 }, (_, index) => <ProductCardSkeleton key={index} />)}
            </div>
          ) : products.length === 0 ? (
            <div className="card">
              <EmptyState
                icon="search"
                title="No products match your filters"
                action={<button type="button" className="btn btn-secondary" onClick={clearFilters}>Clear all filters</button>}
              >
                Try a different search term, widen the price range or browse all categories.
              </EmptyState>
            </div>
          ) : (
            <div className="product-grid">
              {products.map((product) => <ProductCard key={product.id} product={product} onAdd={handleAdd} />)}
            </div>
          )}
        </section>
      </div>
    </div>
  )
}

export default HomePage
