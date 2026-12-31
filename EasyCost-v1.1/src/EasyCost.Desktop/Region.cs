using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace EasyCost.Desktop;

internal sealed class RegionClock : TimeProvider
{
    private static readonly HttpClient Client=new(new HttpClientHandler {UseCookies=false,AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(4)};
    private DateTimeOffset? anchor;
    private long tick;
    public TimeZoneInfo Zone {get;set;}=TimeZoneInfo.Local;
    public override TimeZoneInfo LocalTimeZone=>Zone;
    public override DateTimeOffset GetUtcNow()=>anchor is {} utc ? utc+Stopwatch.GetElapsedTime(tick) : DateTimeOffset.UtcNow;
    public async Task<bool> Sync()
    {
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Head,"https://www.microsoft.com/");
            request.Headers.CacheControl=new(){NoCache=true};
            var start=Stopwatch.GetTimestamp();
            using var reply=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead);
            if((int)reply.StatusCode>=400 || reply.Headers.Date is not {} date || reply.Headers.Age>TimeSpan.FromSeconds(5)) return false;
            tick=Stopwatch.GetTimestamp();
            anchor=date.ToUniversalTime()+(reply.Headers.Age??TimeSpan.Zero)+Stopwatch.GetElapsedTime(start,tick)/2;
            return true;
        }
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException) { return false; }
    }
}

public partial class MainWindow
{
    private record Currency(string Code,string Unit,string Symbol)
    {
        public override string ToString()=>$"{Code} · {Unit}   {Symbol}";
    }
    private static readonly Currency[] currencies=[
        new("CNY","元","¥"),new("USD","美元","US$"),new("EUR","欧元","€"),new("GBP","英镑","£"),
        new("HKD","港元","HK$"),new("TWD","新台币","NT$"),new("JPY","日元","JP¥"),new("SGD","新加坡元","S$"),
        new("AUD","澳元","A$"),new("CAD","加元","C$"),new("KRW","韩元","₩"),new("MYR","林吉特","RM"),
        new("THB","泰铢","฿"),new("INR","印度卢比","₹"),new("CHF","瑞士法郎","CHF")];
    private record Region(string Currency,string Zone,bool? AutoSync=null);
    private bool autoSync=true;
    private Currency currency=currencies[0];
    private string RegionFile=>store.DataFile+".region.json";
    private DateTime Now=>store.Clock.GetLocalNow().DateTime;
    private DateOnly ThisMonth { get { var today=Now;return new(today.Year,today.Month,1); } }
    private DateOnly observed;
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(15)};
    private long lastAttempt;
    private string status="使用系统时间";

    private void InitRegion()
    {
        CurrencyChoice.ItemsSource=currencies;
        var zones=TimeZoneInfo.GetSystemTimeZones();
        ZoneChoice.ItemsSource=zones;
        var zone=store.Clock.LocalTimeZone;
        try
        {
            if(File.Exists(RegionFile) && JsonSerializer.Deserialize<Region>(File.ReadAllText(RegionFile)) is {} saved)
            {
                currency=currencies.FirstOrDefault(c=>c.Code==saved.Currency)??currency;
                zone=zones.FirstOrDefault(z=>z.Id==saved.Zone)??zone;
                autoSync=saved.AutoSync??true;
                AutoSyncTime.IsChecked=autoSync;
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException)
        { RegionNote.Text="无法读取地区设置，暂用默认值。"; }
        CurrencyChoice.SelectedItem=currency;
        ZoneChoice.SelectedItem=zones.FirstOrDefault(z=>z.Id==zone.Id);
        if(store.Clock is RegionClock clock) clock.Zone=zone;
        month=observed=ThisMonth;
        UpdateUnits();
        Start.Now=End.Now=()=>Now;
        timer.Tick+=async (_,_)=>{
            UpdateTime();
            if(autoSync && Stopwatch.GetElapsedTime(lastAttempt)>=TimeSpan.FromHours(1)) await SyncTime();
        };
        Loaded+=async (_,_)=>{
            if(store.Clock is not RegionClock) return;
            timer.Start();
            if(autoSync) await SyncTime();
        };
        Closed+=(_,_)=>timer.Stop();
    }

    private void UpdateUnits()
    {
        BalanceCaption.Text=$"当前总余额（{currency.Unit}）";
        Rows.Columns[^1].Header=$"金额（{currency.Unit}）";
        UpdateTime();
    }
    private void UpdateTime()
    {
        var current=ThisMonth;
        TimeStatus.Text=$"{status}   ·   {Now:yyyy-MM-dd HH:mm}   ·   {store.Clock.LocalTimeZone.DisplayName}";
        if(Nav.SelectedIndex==2 && statsDay!=DateOnly.FromDateTime(Now)) RenderStats();
        if(observed==current) return;
        if(month==observed || month>current) month=current;
        observed=current;
        if(Nav.SelectedIndex==0) RefreshPage();
    }
    private async Task SyncTime()
    {
        if(!SyncButton.IsEnabled || store.Clock is not RegionClock clock) return;
        lastAttempt=Stopwatch.GetTimestamp();
        SyncButton.IsEnabled=false;
        status="正在校时";
        UpdateTime();
        try {status=await clock.Sync()?"网络时间已同步":"校时失败，使用本机或上次校准的时间";}
        finally {SyncButton.IsEnabled=true; UpdateTime();}
    }
    private async void SyncClick(object sender,RoutedEventArgs e)=>await SyncTime();
    private void ApplyRegion(object sender,RoutedEventArgs e)
    {
        if(CurrencyChoice.SelectedItem is not Currency c || ZoneChoice.SelectedItem is not TimeZoneInfo zone) return;
        try
        {
            File.WriteAllText(RegionFile+".tmp",JsonSerializer.Serialize(new Region(c.Code,zone.Id,AutoSyncTime.IsChecked==true)));
            File.Move(RegionFile+".tmp",RegionFile,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { Prompt.Show(this,"无法保存设置，请检查目录权限和可用空间。","保存失败");return; }
        currency=c;
        autoSync=AutoSyncTime.IsChecked==true;
        if(store.Clock is RegionClock clock) clock.Zone=zone;
        UpdateUnits();
        RegionNote.Text="已保存。货币只改变显示单位，不换算金额。历史交易日期保持不变。";
    }
}
