using EasyCost.Domain;
using EasyCost.Infrastructure;
using Microsoft.Data.Sqlite;
using static EasyCost.Domain.Ledger;

int count = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {++count} {name}");
}
void Reject(Action action, string name)
{
    try { action(); } catch (ArgumentException) { Check(true, name); return; }
    throw new Exception(name);
}
var data = new Ledger();
var now = DateTime.Today.AddDays(-1).AddHours(12);
var day = DateOnly.FromDateTime(now);
var prior = day.AddMonths(-1);
var bank = new Account(Guid.NewGuid(), "银行卡", prior, 200000);
var wechat = new Account(Guid.NewGuid(), "微信", prior, 0);
var ali = new Account(Guid.NewGuid(), "支付宝", prior, 0);
foreach (var a in new[] { bank, wechat, ali }) data.Add(a, day);
Reject(() => data.Add(bank with { Id = Guid.NewGuid(), Name = " 银行卡 " }, day), "重复名称");
Check(data.Summary(prior) == (0,0), "期初不计收入");
var t = new Bill(Guid.NewGuid(), Kind.Transfer, 100000, bank.Id, wechat.Id, prior, null, "", "", now.ToUniversalTime());
data.Save(t,now);
data.Save(t,now);
Check(data.Bills.Count()==1 && data.Balance(bank)==100000 && data.Balance(wechat)==100000 && data.Summary(prior)==(0,0), "充值与重复保存");
Reject(() => data.Save(t with {Destination=bank.Id},now), "同账户转账");
Reject(() => data.Save(t with {Day=prior.AddDays(-1)},now), "期初边界");
Reject(() => data.Save(t with {Day=day, Time=new(12,1)},now), "未来时间");
Check(data.Bills.Single()==t,"失败保留原账");
data.Save(t with {Destination=ali.Id,Fen=60000},now);
Check(data.Balance(bank)==140000 && data.Balance(wechat)==0 && data.Balance(ali)==60000,"更换转入账户及金额");
data.Delete(t.Id);
Check(data.Balance(bank)==200000 && data.Balance(ali)==0,"删除转账");
var expense=t with {Kind=Kind.Expense, Destination=null,Category="购物",Fen=300};
data.Save(expense,now);
data.Save(expense with {Id=Guid.NewGuid(),Day=day,Kind=Kind.Refund},now);
Check(data.Summary(prior)==(0,300) && data.Summary(day)==(0,-300),"跨月退款");
data.Save(expense with {Kind=Kind.Income,Category="工资",Day=day},now);
Check(data.Summary(prior)==(0,0) && data.Summary(day)==(300,-300),"跨月修改类型");
Check(ParseFen("0.10")+ParseFen("0.20")==30,"整数分");
foreach (string s in new[]{"","0","-1","1.001","92233720368547758.08"}) Reject(()=>ParseFen(s),"拒绝非法金额 "+s);

var path=Path.Combine(Path.GetTempPath(),"EasyCost-"+Guid.NewGuid(),"Data","ledger.db");
{
    var toolsPath=Path.Combine(Path.GetDirectoryName(path)!,"tools.db");
    var editStore=new LedgerStore(toolsPath);
    editStore.Add(bank);
    editStore.Add(wechat);
    editStore.Save(t,Guid.NewGuid());
    editStore.Save(t,Guid.NewGuid(),1,true);
    var removed=editStore.DeletedBills().Single();
    editStore.RestoreBill(removed.Id,removed.Version);
    Reject(()=>editStore.RestoreBill(removed.Id,removed.Version),"拒绝重复恢复");
    var reopened=new LedgerStore(toolsPath);
    Check(reopened.DeletedBills().Length==0 && reopened.Book.Balance(bank)==100000 &&
        reopened.Book.Balance(wechat)==100000 && reopened.Book.Find(t.Id)!.Version==3,"回收站恢复转账两端及版本");
    var purchase=expense with {Id=Guid.NewGuid(),Day=day};
    var returned=purchase with {Id=Guid.NewGuid(),Kind=Kind.Refund};
    reopened.AddBatch([purchase,returned]);
    Reject(()=>reopened.Recategorize([purchase,t],"餐饮"),"批量包含转账时拒绝");
    Check(new LedgerStore(toolsPath).Book.Find(purchase.Id)!.Category=="购物","批量失败整批回滚");
    reopened.Recategorize([purchase,returned],"餐饮");
    Check(new LedgerStore(toolsPath).Book.Bills.Count(b=>b.Category=="餐饮")==2,"同时修改退款及支出分类");
    Check(reopened.Book.BalanceAt(bank,prior)==100000 && reopened.Book.BalanceAt(bank,day)==100000,"历史日终余额含转账和退款");
    var exportRow=purchase with {Note="=123,\"测试\"\n下一行"};
    var csvFile=toolsPath+".csv";
    BillExport.Save(csvFile,reopened.Book,[exportRow],false);
    Check(File.ReadAllText(csvFile).Contains("\"'=123,\"\"测试\"\"\n下一行\""),"CSV 防公式与换行引号转义");
    var excelFile=toolsPath+".xlsx";
    BillExport.Save(excelFile,reopened.Book,[exportRow],true);
    var savedRow=Statement.Read(excelFile,bank,new Ledger(),DateTime.Now).Rows.Single();
    Check(savedRow.Fen==purchase.Fen && savedRow.Note==exportRow.Note,"Excel 保留金额及文本");
    Reject(()=>BillExport.Save(toolsPath,reopened.Book,[exportRow],false),"拒绝覆盖数据库文件");
}
var store=new LedgerStore(path);
Check(new LedgerStore(path).Book.Accounts.Count==0,"重开空库");
foreach(var a in new[]{bank,wechat,ali}) store.Add(a);
var stale=new LedgerStore(path);
var request=Guid.NewGuid();
store.Save(t,request);
store.Save(t,request);
Check(new LedgerStore(path).Book.Bills.Count()==1,"请求回执防重");
Reject(()=>stale.Save(expense with {Id=Guid.NewGuid()},Guid.NewGuid()),"拒绝过期窗口");
void Sql(string sql)
{
    using var db=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=path,Pooling=false}.ToString());
    db.Open();
    using var cmd=db.CreateCommand();
    cmd.CommandText=sql;
    cmd.ExecuteNonQuery();
}
Sql("CREATE TRIGGER fail BEFORE INSERT ON entries WHEN NEW.delta_fen>0 BEGIN SELECT RAISE(ABORT,'test'); END");
var changed=t with {Destination=ali.Id,Fen=60000};
try { store.Save(changed,Guid.NewGuid(),1); throw new Exception("未触发模拟故障"); }
catch(SqliteException ex) when(ex.SqliteErrorCode==19) { }
var disk=new LedgerStore(path).Book;
Check(disk.Balance(bank)==100000 && disk.Balance(wechat)==100000 && disk.Balance(ali)==0 &&
    store.Book.Balance(bank)==100000,"转入失败时回滚转出、交易头及界面");
Sql("DROP TRIGGER fail");
var backup=store.Backup(directory:Path.Combine(store.BackupFolder,"中文目录"));
store.Save(changed,Guid.NewGuid(),1);
disk=new LedgerStore(path).Book;
Check(disk.Balance(bank)==140000 && disk.Balance(wechat)==0 && disk.Balance(ali)==60000 &&
    disk.Bills.Single().Version==2,"修改后重开");
Check(new LedgerStore(backup).Book.Balance(wechat)==100000,"独立备份可重开");
store.Save(changed,Guid.NewGuid(),2,true);
Check(!new LedgerStore(path).Book.Bills.Any(),"软删除重开");
store.Save(expense with {Id=Guid.NewGuid()},Guid.NewGuid());
store.Save(expense with {Id=Guid.NewGuid(),Kind=Kind.Refund,Day=day},Guid.NewGuid());
disk=new LedgerStore(path).Book;
Check(disk.Summary(prior)==(0,300) && disk.Summary(day)==(0,-300),"数据库跨月退款");
Check(!store.Restore(backup,(_,_)=>false) && store.Book.Bills.Count()==2,"取消恢复");
var broken=Path.Combine(store.BackupFolder,"broken.db");
File.WriteAllText(broken,"broken");
try {store.Restore(broken,(_,_)=>true);throw new Exception("损坏备份未拦截");}
catch(SqliteException) {Check(new LedgerStore(path).Book.Bills.Count()==2,"损坏备份不覆盖");}
Sql("CREATE TRIGGER stop_restore BEFORE INSERT ON entries BEGIN SELECT RAISE(ABORT,'test'); END");
try {store.Restore(backup,(_,_)=>true);throw new Exception("恢复故障未触发");}
catch(SqliteException ex) when(ex.SqliteErrorCode==19) {Check(new LedgerStore(path).Book.Bills.Count()==2,"恢复中断自动回滚");}
Sql("DROP TRIGGER stop_restore");
store.Restore(backup,(accounts,bills)=>accounts==3 && bills==1);
Check(new LedgerStore(path).Book.Balance(wechat)==100000 && store.Book.Bills.Count()==1,"恢复备份并复核");
Reject(()=>store.ChangeAccount(bank with {Opening=1}),"锁定期初金额");
Reject(()=>store.ChangeAccount(bank with {Start=day}),"禁止推迟期初");
Reject(()=>store.ChangeAccount(bank with {Name=" 微信 "}),"改名查重");
store.ChangeAccount(bank with {Name="新银行卡",Start=prior.AddDays(-1)});
store.Move(bank.Id,1);
store.ChangeAccount(ali with {Opening=500});
disk=new LedgerStore(path).Book;
Check(disk.Accounts[1].Name=="新银行卡" && disk.Balance(disk.Accounts[1])==100000 &&
    disk.Accounts[1].Start==prior.AddDays(-1) && disk.Accounts[2].Opening==500,"重开保留顺序、期初与引用");
Check(disk.Query(prior,prior,wechat.Id,Kind.Transfer).Count()==1 &&
    disk.Query(prior,prior,bank.Id).Count()==1 && disk.Query().Count()==1,"边界日期与转账去重");
Reject(()=>disk.Query(day,prior),"日期倒置");
store.Save(expense with {Id=Guid.NewGuid(),Note="订单 ABC"},Guid.NewGuid());
Check(store.Book.Query(prior,day,bank.Id,Kind.Expense,"购物","abc").Single().Fen==300 &&
    !store.Book.Query(prior,day,wechat.Id,Kind.Expense,"购物","abc").Any(),"组合筛选与备注模糊查询");
store.Save(t,Guid.NewGuid(),1,true);
Reject(()=>store.ChangeAccount(wechat with {Opening=1}),"软删除后仍锁定期初");
var history=new Ledger();
history.Add(wechat,day);
var debit=expense with {AccountId=wechat.Id,Time=new(9,0)};
var credit=debit with {Id=Guid.NewGuid(),Kind=Kind.Income,Category="工资",Time=new(10,0)};
history.Save(debit,now);
history.Save(credit,now);
Check(history.Balance(wechat)==0 && history.FirstNegative(wechat,prior)==prior,"当前已回正仍提示历史负余额");
history.Save(debit with {Time=null},now);
Check(history.FirstNegative(wechat,prior)==null,"日期账单按日终检查");
history.Save(credit with {Day=day},now);
Check(history.FirstNegative(wechat,prior)==prior,"跨月移走收入产生历史负余额");

var clock=new SimulatedClock();
var root=Path.Combine(Path.GetTempPath(),"EC-"+Guid.NewGuid().ToString("N"));
var testFile=Path.Combine(root,"Data","ledger.db");
var rotation=new LedgerStore(testFile,clock);
rotation.SetBackupFolder(Path.Combine(root,"副本"));
rotation.Add(bank);
var first=rotation.LastBackup!;
var initialHash=File.ReadAllBytes(first);
rotation.Add(wechat);
Check(initialHash.SequenceEqual(File.ReadAllBytes(first)) && new LedgerStore(first).Book.Accounts.Count==0,"当日首次写入前只生成一次快照");
var manual=rotation.Backup();
var bytes=File.ReadAllBytes(manual);
for(int i=1;i<=30;i++)
{
    clock.Advance();
    rotation=new LedgerStore(testFile,clock);
    rotation.Backup(true);
}
Check(Directory.GetFiles(rotation.BackupFolder,"daily-*.db").Length==30 &&
    new LedgerStore(first).Book.Accounts.Count==2 && File.ReadAllBytes(manual).SequenceEqual(bytes),
    "31 天跨启动轮换 30 份，手动备份未变");
var saved=rotation.LastBackup;
Check(new LedgerStore(testFile,clock).LastBackup==saved,"最近成功备份重启保留");
File.WriteAllText(saved!,"corrupt");
try {rotation.Add(ali);throw new Exception("损坏快照未阻断");}
catch(InvalidDataException){Check(rotation.Book.Accounts.Count==2 && rotation.BackupProblem!=null,"损坏自动副本拦截普通写入");}
rotation=new LedgerStore(testFile,clock);
Check(rotation.BackupProblem!=null,"重启保留失败提示");
rotation.AllowUnprotectedWrite=()=>true;
rotation.Add(ali);
Check(rotation.Book.Accounts.Count==3 && rotation.BackupProblem!=null,"明确同意后仅本次继续记账");
rotation.SetBackupFolder(Path.Combine(root,"新目录"));
Check(File.Exists(rotation.RetryBackup()) && rotation.BackupProblem==null && File.ReadAllText(saved!)=="corrupt","换目录重试保留异常原件");
var blockedPath=Path.Combine(root,"blocked","Data","ledger.db");
var blocked=new LedgerStore(blockedPath);
File.WriteAllText(blocked.BackupFolder,"occupied");
blocked.AllowUnprotectedWrite=()=>true;
try {blocked.Restore(manual,(_,_)=>true);throw new Exception("未阻断恢复");}
catch(IOException){Check(!new LedgerStore(blockedPath).Book.Accounts.Any(),"快照目录不可写时恢复不得绕过");}
rotation.Restore(manual,(_,_)=>true);
var before=rotation.LastBackup!;
Check(rotation.Book.Accounts.Count==2 && Path.GetFileName(before).StartsWith("before-restore-"),"恢复生成专用快照");
rotation.Restore(before,(_,_)=>true);
Check(new LedgerStore(testFile,clock).Book.Accounts.Count==3,"恢复前快照可找回新增账户");

rotation.BeforeSnapshotWrite=()=>throw new IOException("simulated disk full",unchecked((int)0x80070070));
var savedBeforeFailure=rotation.LastBackup;
try {rotation.Restore(manual,(_,_)=>true);throw new Exception("磁盘满未阻止恢复");}
catch(IOException)
{
    Check(rotation.BackupProblem?.Contains("空间不足")==true && rotation.LastBackup==savedBeforeFailure &&
        new LedgerStore(testFile,clock).Book.Accounts.Count==3,"模拟磁盘满，旧快照和账本均保留");
}
rotation.BeforeSnapshotWrite=null;
Check(File.Exists(rotation.RetryBackup()) && rotation.BackupProblem==null,"释放空间后重试快照");
var incompatible=Path.Combine(root,"future.db");
File.Copy(manual,incompatible);
using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=incompatible,Pooling=false}.ToString()))
{
    db.Open();
    using var cmd=db.CreateCommand();
    cmd.CommandText="PRAGMA user_version=99";
    cmd.ExecuteNonQuery();
}
try {rotation.Restore(incompatible,(_,_)=>true);throw new Exception("未阻止未知版本");}
catch(InvalidDataException){ Check(rotation.Book.Accounts.Count==3,"拒绝高版本备份"); }

Acceptance.Run();
if(args.Contains("--upgrade"))
{
    string source=Path.GetFullPath("artifacts/qa/W6-sample.db");
    var target=Path.Combine(root,"upgraded","Data","ledger.db");
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    File.Copy(source,target);
    var upgraded=new LedgerStore(target);
    var original=upgraded.Book;
    Check(original.Accounts.Count==4 && original.Bills.Count==5 &&
        original.Accounts.Sum(original.Balance)==1186900 && original.Summary(original.Bills[0].Day)==(800000,263100),
        "原版 W6 示例账本金额与月汇总");
    var originalShortcuts=upgraded.LoadShortcuts();
    var extra=original.Bills.First(b=>b.Kind==Kind.Expense) with {Id=Guid.NewGuid(),Fen=12};
    upgraded.Save(extra,Guid.NewGuid());
    upgraded=new LedgerStore(target);
    Check(upgraded.Book.Bills.Count==6 && upgraded.Book.Accounts.Sum(upgraded.Book.Balance)==1186888,
        "升级后写入 0.12 元并重开");
    upgraded.Restore(source,(_,_)=>true);
    var rescuer=upgraded.LastBackup!;
    upgraded=new LedgerStore(target);
    Check(upgraded.Book.Accounts.SequenceEqual(original.Accounts) && upgraded.Book.Bills.SequenceEqual(original.Bills)
        && originalShortcuts!=null && upgraded.LoadShortcuts()==originalShortcuts,"恢复旧库逐笔核对与快捷键一致");
    upgraded.Restore(rescuer,(_,_)=>true);
    Check(upgraded.Book.Find(extra.Id)?.Fen==12,"回退找回升级后新增账单");
}

{
    var walletPath=Path.Combine(Path.GetTempPath(),"EC-wallet-"+Guid.NewGuid(),"Data","ledger.db");
    LedgerStore OpenWallets()=>new LedgerStore(walletPath,seedWallets:true);
    var wallets=OpenWallets();
    var wx=wallets.Book.Accounts[0];
    var alipay=wallets.Book.Accounts[1];
    Check(wx.Name=="微信" && alipay.Name=="支付宝" && wallets.Book.Accounts.All(a=>a.Opening==0),"新账本预设双钱包");
    wallets.DeleteAccount(wx.Id);
    wallets=OpenWallets();
    Check(wallets.Book.Accounts.Single()==alipay,"预设删除后重开不补建");
    wallets.AddWallets();
    wallets.AddWallets();
    wx=wallets.Book.Accounts[1];
    Check(wx.Name=="微信" && wallets.Book.Accounts.Count==2,"补齐不重复");
    var link=t with {Id=Guid.NewGuid(),Day=wx.Start,AccountId=wx.Id,Destination=alipay.Id};
    wallets.Save(link,Guid.NewGuid());
    Reject(()=>wallets.DeleteAccount(wx.Id),"转出方不可删除");
    Reject(()=>wallets.DeleteAccount(alipay.Id),"转入方不可删除");
    wallets.Save(link,Guid.NewGuid(),1,true);
    wallets.DeleteAccount(wx.Id);
    wallets.DeleteAccount(alipay.Id);
    wallets=OpenWallets();
    Check(!wallets.Book.Accounts.Any() && !wallets.Book.Bills.Any(),"已删流水保留引用且允许删除最后账户");
    wallets.AddWallets();
    wallets.Add(bank);
    wallets.DeleteAccount(wallets.Book.Accounts[1].Id);
    wallets.Add(ali);
    Check(OpenWallets().Book.Accounts.SequenceEqual(wallets.Book.Accounts),"同名重建及删除后顺序持久化");
}

{
    var f=Path.Combine(Path.GetTempPath(),"EC-13-"+Guid.NewGuid(),"Data","ledger.db");
    var local=new LedgerStore(f);
    local.Add(bank);
    var custom=new CategoryOption("宠物",false,"shop",3);
    var preset=new BillPreset("猫粮",Kind.Expense,2800,bank.Id,null,"宠物","每月");
    local.SaveTools(new([custom],[preset]));
    var item=expense with {Id=Guid.NewGuid(),AccountId=bank.Id,Day=day,Category="宠物",Fen=2800};
    local.Save(item,Guid.NewGuid());
    var originalMonth=local.Book.Summary(day);
    var split=local.Book.Breakdown(day);
    local.Save(item with {Id=Guid.NewGuid(),Category="余额校准",Fen=1200},Guid.NewGuid());
    local.Save(item with {Id=Guid.NewGuid(),Category="余额校准",Kind=Kind.Income,Fen=500},Guid.NewGuid());
    local=new LedgerStore(f);
    Check(local.Book.Balance(bank)==bank.Opening-3500 && local.Book.Summary(day)==originalMonth &&
        local.Book.Breakdown(day)==split,"余额校准计入余额且不影响月收支");
    Check(local.LoadTools().Templates.Single()==preset && local.Book.Bills.Any(b=>b.Category=="宠物"),"自定义分类、模板重启保留");
    var copy=local.Backup();
    local.SaveTools(new([custom with {Hidden=true}],[]));
    Check(local.LoadTools().Categories.Single().Hidden && local.Book.Bills.Count==3,"停用分类保留流水");
    local.Restore(copy,(_,_)=>true);
    Check(local.LoadTools().Categories.Single()==custom && local.LoadTools().Templates.Single()==preset,"备份恢复分类与模板");
    Reject(()=>local.SaveTools(new([custom,custom],[])),"拦截重名分类");
}

{
    var leap=new DateOnly(2024,2,29);
    Bill Sample(Kind type,long fen,string category)=>new(Guid.NewGuid(),type,fen,bank.Id,null,leap,null,category,"",default);
    Bill[] entries=[Sample(Kind.Expense,500,"餐饮"),Sample(Kind.Refund,600,"餐饮"),
        Sample(Kind.Transfer,300,""),Sample(Kind.Income,1000,"余额校准"),Sample(Kind.Income,999,"工资") with {Day=leap.AddDays(1)}];
    var daily=Statistics.Calculate(entries,leap,leap,Interval.Day);
    Check(daily.Trend.Length==29 && daily.Count==2 && daily.Net==-100 && daily.SavingsRate==null &&
        daily.Categories.Single().Expense==500,"闰月净退款、无收入、转账和校准排除");
    var monthly=Statistics.Calculate(entries,leap,leap.AddDays(1),Interval.Month);
    Check(monthly.Trend.Length==3 && monthly.Income==999 && monthly.Surplus==1099 && monthly.SavingsRate>1,"逐月汇总及跨月收入");
    var prev=daily.Previous(entries,Interval.Day)!;
    Check(prev.Trend.Length==31 && prev.Trend[^1].To==new DateOnly(2024,1,31),"完整闰月对比完整上月");
    var partialMonth=Statistics.Calculate(entries,leap.AddDays(11),leap.AddDays(11),Interval.Day);
    Check(partialMonth.Previous(entries,Interval.Day)!.Trend.Length==11,"当月环比截至上月同日");
    var source=bank with {Start=leap.AddDays(-1),Opening=1000};
    var dest=bank with {Id=Guid.NewGuid(),Start=leap,Opening=200};
    entries[2]=entries[2] with {Destination=dest.Id};
    var all=daily.Balances([source,dest],entries,null);
    Check(all[^3]==0 && all[^2]==1000 && all[^1]==2300,"资产计入期初和校准，排除内部转账");
    Check(daily.Balances([source,dest],entries,dest.Id)[^1]==500 && daily.Balances([source,dest],entries,source.Id)[^1]==1800,"单账户资产转入转出");
    var annual=Statistics.Calculate(entries,leap,leap,Interval.Year);
    Check(annual.Trend.Length==5 && annual.Trend[0].From.Year==2020 && annual.Trend[^1].Net==-100,"五年趋势及截止日");
}
{
    var vaultroot=Path.Combine(Path.GetTempPath(),"EC20-"+Guid.NewGuid());
    var vaultpath=Path.Combine(vaultroot,"Data","ledger.db");
    var vault=new LedgerStore(vaultpath);
    var feb=new DateOnly(2024,2,1);
    var acct=bank with {Start=feb};
    vault.Add(acct);
    var vaultbefore=vault.Backup();
    var rule=new StandingOrder(Guid.NewGuid(),acct.Id,"房租",Kind.Expense,250000,"居住",feb,31,true);
    var plans=new Plans([new Budget(feb,"",400000)],[rule]);
    vault.SavePlans(plans);
    Check(vault.Due(rule,feb.AddDays(28)).Single().Day.Day==29,"月末周期账单闰日");
    var csv=Path.Combine(vaultroot,"微信.csv");
    File.WriteAllText(csv,"微信支付账单\n交易时间,交易类型,商品,收/支,金额(元),当前状态,交易单号\n2024-02-10 11:12:34,商户消费,咖啡,支出,¥18.20,支付成功,12345\n2024-02-10 11:12:34,商户消费,咖啡,支出,¥18.20,支付成功,12345\n2024-02-10,转账,转账,收入,30,已收钱,77777");
    var wxStatement=Statement.Read(csv,acct,vault.Book,DateTime.Now);
    Check(wxStatement.Rows.Single().Category=="餐饮" && wxStatement.Duplicates==1 && wxStatement.Ignored==1,"微信导入过滤和去重");
    var imported=vault.Book.Copy();
    imported.Save(wxStatement.Rows.Single(),DateTime.Now);
    File.WriteAllText(csv,File.ReadAllText(csv).Replace("12345","54321"));
    var similar=Statement.Read(csv,acct,imported,DateTime.Now);
    Check(similar.Rows.Length==0 && similar.ReviewRows.Length==1 && similar.Duplicates==1 &&
        similar.TradeNumbers[similar.ReviewRows[0].Id]=="54321","不同单号同分钟同金额可复核，同单号只出现一次");
    imported.Save(similar.ReviewRows.Single(),DateTime.Now);
    Check(Statement.Read(csv,acct,imported,DateTime.Now).Duplicates==2,"复核入账后重新导入仍可去重");
    File.WriteAllText(csv,"交易日期,收/支,金额\n2024-02-10,支出,12\n2024-02-10,支出,12");
    var noNumber=Statement.Read(csv,acct,vault.Book,DateTime.Now);
    Check(noNumber.Rows.Single().Id!=noNumber.ReviewRows.Single().Id,"无单号的两笔相同消费可以分别入账");
    File.WriteAllText(csv,"交易时间,交易分类,商品说明,收/支,金额,交易状态,交易订单号\n2024-02-10,交通出行,地铁,支出,3.80,交易成功,88888");
    Check(Statement.Read(csv,acct,vault.Book,DateTime.Now).Rows.Single().Fen==380,"支付宝中文表头");
    File.WriteAllText(csv,"交易日期,借方金额,贷方金额,摘要\n2024-02-10,0,3500.90,工资");
    Check(Statement.Read(csv,acct,vault.Book,DateTime.Now).Rows.Single().Category=="工资","银行借贷双列");
    var workbook=Path.Combine(vaultroot,"账单.xlsx");
    using(var zip=System.IO.Compression.ZipFile.Open(workbook,System.IO.Compression.ZipArchiveMode.Create))
    {
        using var writer=new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
        writer.Write("""
        <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>
          <row><c r="A1" t="inlineStr"><is><t>交易时间</t></is></c><c r="C1" t="inlineStr"><is><t>金额(元)</t></is></c>
          <c r="D1" t="inlineStr"><is><t>收/支</t></is></c></row>
          <row><c r="A2"><v>45332.5</v></c><c r="C2"><v>39.90</v></c><c r="D2" t="inlineStr"><is><t>支出</t></is></c></row>
        </sheetData></worksheet>
        """);
    }
    var xlsxBill=Statement.Read(workbook,acct,vault.Book,DateTime.Now).Rows.Single();
    Check(xlsxBill.Time==new TimeOnly(12,0) && xlsxBill.Fen==3990,"XLSX 空列和数值时间");
    var secret=Guid.NewGuid().ToString();
    vault.Protect(secret);
    Check(LedgerStore.Encrypted(vaultpath) && vault.Matches(secret) && !vault.Matches("invalid"),"启用密码并验证");
    try {new LedgerStore(vaultpath,password:"wrong");throw new Exception("密码未校验");}
    catch(System.Security.Cryptography.CryptographicException){Check(true,"拒绝错误密码");}
    vault=new LedgerStore(vaultpath,password:secret);
    var date=feb.AddMonths(2);
    Check(vault.PostOrders(plans,[rule],date)==2 && vault.PostOrders(plans,[rule],date)==0,"跨月补记与重复防护");
    var vaultsaved=vault.Backup();
    Check(LedgerStore.Encrypted(vaultsaved) && LedgerStore.Encrypted(vault.Backup(true)),"自动和手动备份加密");
    vault=new LedgerStore(vaultpath,password:secret);
    Check(vault.Book.Bills.Count==2 && vault.LoadPlans().Limits.Single().Fen==400000,"加密账本重启");
    Check(vault.Restore(vaultbefore,(_,_)=>true) && vault.LoadPlans().Orders.Length==0 && LedgerStore.Encrypted(vaultpath),"恢复旧备份仍保留加密");
    Check(vault.Restore(vaultsaved,(_,_)=>true) && vault.Book.Bills.Count==2 && vault.LoadPlans().Orders.Length==1,"恢复加密备份与计划");
    var otherPath=Path.Combine(vaultroot,"second","Data","ledger.db");
    var otherStore=new LedgerStore(otherPath);
    var otherPass=Guid.NewGuid().ToString();
    otherStore.Protect(otherPass);
    Check(otherStore.Restore(vaultsaved,(_,_)=>true,password:secret) &&
        new LedgerStore(otherPath,password:otherPass).Book.Bills.SequenceEqual(vault.Book.Bills),"跨账本恢复加密备份并沿用目标密码");
    var corrupt=Path.Combine(vaultroot,"tampered.db");
    var damagedBytes=File.ReadAllBytes(vaultsaved);
    damagedBytes[^1]^=1;
    File.WriteAllBytes(corrupt,damagedBytes);
    try {otherStore.Restore(corrupt,(_,_)=>true,password:secret);throw new Exception("损坏备份未拒绝");}
    catch(System.Security.Cryptography.CryptographicException){Check(otherStore.Book.Bills.Count==2,"拒绝损坏备份且保留原账本");}
    var sample=vault.Book.Bills.First() with {Id=Guid.NewGuid()};
    Reject(()=>vault.AddBatch([sample,sample with {Id=Guid.NewGuid(),Fen=-1}]),"批量记账失败回滚");
    Check(new LedgerStore(vaultpath,password:secret).Book.Bills.Count==2,"验证回滚后重启");
}
FinanceChecks.Run(Check,Reject);
FileChecks.Run(Check,Reject);
sealed class SimulatedClock : TimeProvider
{
    private DateTimeOffset instant=DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow()=>instant;
    public void Advance()=>instant=instant.AddDays(1);
}
