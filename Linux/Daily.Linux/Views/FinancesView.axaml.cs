using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Services.Finances;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class FinancesView : UserControl
{
    private readonly IFinancesService _finances;
    private readonly IMacroService _macro;
    private readonly IHeatmapService _heatmap;
    private bool _loaded;

    public FinancesView()
    {
        InitializeComponent();
        _finances = App.Services.GetRequiredService<IFinancesService>();
        _macro = App.Services.GetRequiredService<IMacroService>();
        _heatmap = App.Services.GetRequiredService<IHeatmapService>();
        _finances.OnSmartLedgerUpdated += () => Dispatcher.UIThread.Post(() => _ = LoadLedgerAsync(false));
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var cards = new[] { LedgerSummaryCard, LedgerEditorCard, LedgerTxCard, MarketsCard, MacroCard, HeatmapCard };
        if (skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(skin);
            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            if (Application.Current?.Resources["LcarsFont"] is FontFamily f)
                TitleText.FontFamily = f;
            TitleText.Text = "TREASURY // FINANCES & SMARTLEDGER";
        }
        else
        {
            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
            TitleText.FontFamily = FontFamily.Default;
            TitleText.Text = "Finances & SmartLedger";
        }
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        _loaded = true;
        await Task.WhenAll(LoadLedgerAsync(false), LoadMacroAndHeatmapAsync(false));
    }

    public async Task LoadLedgerAsync(bool forceRefresh)
    {
        try
        {
            var ledger = await _finances.GetSmartLedgerAsync(forceRefresh);
            var text = ledger?.LedgerText ?? SmartLedgerParser.DefaultLedgerText;
            LedgerTextBox.Text = text;
            UpdateLedgerSummary(text);

            var txs = await _finances.GetLedgerTransactionsAsync();
            LedgerTxText.Text = txs.Count == 0
                ? "No individual ledger transactions cached yet."
                : string.Join("\n", txs.Take(20).Select(t => $"{t.CreatedAt:MM-dd}  {t.Source} -> {t.Target,-12} {t.Amount,8:0.##}"));
        }
        catch (Exception ex)
        {
            LedgerSummaryText.Text = $"SmartLedger warning: {ex.Message}";
        }
    }

    private void UpdateLedgerSummary(string text)
    {
        try
        {
            var parsed = SmartLedgerParser.Parse(text);
            LedgerSummaryText.Text = $"Incoming: {parsed.IncomingTotal:N2}  ·  Outgoing: {parsed.OutgoingTotal:N2}  ·  Balance: {parsed.BalanceTotal:N2}  ·  Net Worth: {parsed.NetWorth:N0} (~{parsed.NetWorthEUR:N0}€)";
        }
        catch
        {
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            LedgerSummaryText.Text = $"Loaded SmartLedger ({lines} lines · {text.Length:N0} chars)";
        }
    }

    private async Task LoadQuotesAsync(IEnumerable<string> symbols, bool forceRefresh)
    {
        try
        {
            var symList = symbols.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim().ToUpperInvariant()).Distinct().ToList();
            if (symList.Count == 0) symList = ["AAPL", "MSFT", "NVDA", "BTC-USD", "EURUSD=X"];
            QuotesListText.Text = "Fetching live quotes...";

            var quotes = await _finances.GetStockQuotesAsync(symList, forceRefresh);
            if (quotes.Count == 0)
            {
                QuotesListText.Text = "No quotes returned (check internet connection or ticker symbols).";
                return;
            }

            QuotesListText.Text = string.Join("\n", quotes.Select(q =>
            {
                var arrow = q.Change >= 0 ? "▲" : "▼";
                return $"{q.Symbol,-10} {q.CurrentPrice,12:N2} {q.Currency,-3}  {arrow} {q.Change:+0.00;-0.00} ({q.PercentChange:+0.00;-0.00}%)  {q.CompanyName}";
            }));
        }
        catch (Exception ex)
        {
            QuotesListText.Text = $"Quotes error: {ex.Message}";
        }
    }

    private async Task LoadMacroAndHeatmapAsync(bool forceRefresh)
    {
        try
        {
            var macroTask = _macro.GetMacroIndicatorsAsync(forceRefresh);
            var heatTask = _heatmap.GetGlobalHeatmapDataAsync(forceRefresh);
            await Task.WhenAll(macroTask, heatTask);

            var macros = macroTask.Result;
            MacroText.Text = macros.Count == 0
                ? "No macro indicators available."
                : string.Join("\n", macros.Select(m =>
                    $"{m.Emoji} {m.Name,-14} ({m.Pillar,-10}) {m.CurrencySymbol}{m.CurrentPrice,10:N2}  {m.PercentChange:+0.00;-0.00}%  — {m.Insight}"));

            var countries = heatTask.Result.OrderByDescending(c => c.RealRate).ToList();
            HeatmapText.Text = countries.Count == 0
                ? "No global heatmap data available."
                : string.Join("\n", countries.Take(24).Select(c =>
                    $"{c.CountryCode,-3} {c.CountryName,-16} ({c.CurrencyCode})  Rate {c.InterestRate,5:0.00}%  Infl {c.InflationRate,5:0.00}%  Real {c.RealRate,+5:0.00}%  [{c.Region}]"));
        }
        catch (Exception ex)
        {
            MacroText.Text = $"Macro warning: {ex.Message}";
        }
    }

    private async void OnSaveLedgerClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var text = LedgerTextBox.Text ?? string.Empty;
            await _finances.SaveSmartLedgerAsync(text);
            UpdateLedgerSummary(text);
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            StatusText.Text = $"Saved & synced SmartLedger at {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { StatusText.Text = $"Save error: {ex.Message}"; }
    }

    private async void OnReloadLedgerClick(object? sender, RoutedEventArgs e) => await LoadLedgerAsync(forceRefresh: true);
    private async void OnLoadQuotesClick(object? sender, RoutedEventArgs e)
    {
        var syms = (TickerBox.Text ?? "").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        await LoadQuotesAsync(syms, forceRefresh: true);
    }

    private async void OnLoadWatchlistClick(object? sender, RoutedEventArgs e)
    {
        var wl = await _finances.GetWatchlistSymbolsAsync(forceRefresh: true);
        await LoadQuotesAsync(wl, forceRefresh: true);
    }

    private async void OnRefreshAllClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Refreshing SmartLedger, Macro & Heatmap...";
        await Task.WhenAll(LoadLedgerAsync(true), LoadMacroAndHeatmapAsync(true));
        StatusText.Text = $"Updated {DateTime.Now:HH:mm:ss}";
    }
}
