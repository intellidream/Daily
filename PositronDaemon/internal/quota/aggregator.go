package quota

import (
	"context"
	"sync"
	"time"

	"github.com/intellidream/daily/positron-daemon/internal/adapters"
	"github.com/intellidream/daily/positron-daemon/internal/protocol"
)

const minForceRefreshInterval = 30 * time.Second

// Aggregator caches provider quota snapshots with a configurable TTL and rate-limits manual refreshes.
type Aggregator struct {
	adapters []adapters.ProviderAdapter
	ttl      time.Duration

	mu          sync.Mutex
	cached      *protocol.QuotaSnapshot
	lastRefresh time.Time
}

// NewAggregator creates a quota aggregator with the given TTL.
func NewAggregator(adapterList []adapters.ProviderAdapter, ttl time.Duration) *Aggregator {
	if ttl <= 0 {
		ttl = 15 * time.Minute
	}
	return &Aggregator{
		adapters: adapterList,
		ttl:      ttl,
	}
}

// Snapshot returns cached quotas when fresh, or queries all adapters concurrently.
// Manual force refreshes are rate-limited to at most once every 30 seconds.
func (a *Aggregator) Snapshot(ctx context.Context, forceRefresh bool) protocol.QuotaSnapshot {
	a.mu.Lock()
	now := time.Now()
	if a.cached != nil {
		age := now.Sub(a.lastRefresh)
		if !forceRefresh && age < a.ttl {
			snap := *a.cached
			a.mu.Unlock()
			return snap
		}
		if forceRefresh && age < minForceRefreshInterval {
			snap := *a.cached
			a.mu.Unlock()
			return snap
		}
	}
	a.mu.Unlock()

	results := make([]*protocol.ProviderQuota, len(a.adapters))
	var wg sync.WaitGroup
	qCtx, cancel := context.WithTimeout(ctx, 25*time.Second)
	defer cancel()

	for i, ad := range a.adapters {
		wg.Add(1)
		go func(idx int, p adapters.ProviderAdapter) {
			defer wg.Done()
			pq, err := p.FetchQuota(qCtx)
			if err != nil {
				results[idx] = &protocol.ProviderQuota{
					Provider: p.ID(),
					Source:   "official_cli",
					Error:    err.Error(),
				}
				return
			}
			results[idx] = pq
		}(i, ad)
	}
	wg.Wait()

	providers := make([]protocol.ProviderQuota, 0, len(results))
	for _, pq := range results {
		if pq != nil {
			providers = append(providers, *pq)
		}
	}
	snap := protocol.QuotaSnapshot{
		CollectedAt: time.Now().UTC(),
		Providers:   providers,
	}

	a.mu.Lock()
	a.cached = &snap
	a.lastRefresh = time.Now()
	a.mu.Unlock()

	return snap
}
