using EasyCost.Domain;
using EasyCost.Infrastructure;

static class FileChecks
{
    public static void Run(Action<bool,string> check,Action<Action,string> reject)
    {
        var path=Path.Combine(Path.GetTempPath(),"EasyCost-Files-"+Guid.NewGuid(),"Data","ledger.db");
        var store=new LedgerStore(path);
        var date=new DateOnly(2024,1,1);
        var cash=new Account(Guid.NewGuid(),"现金",date,20000);
        store.Add(cash);
        var original=new Bill(Guid.NewGuid(),Kind.Expense,1250,cash.Id,null,date,null,"餐饮","咖啡",default);
        store.Save(original,Guid.NewGuid());
        var legacy=store.Backup();
        var pdf=new BillFile("电子发票.pdf","%PDF-1.4\n%%EOF"u8.ToArray());
        var png=new BillFile("小票.png",Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        var request=Guid.NewGuid();
        void Save()=>store.SaveWithFiles(original,request,1,"#旅途，报销 Travel travel 旅途",[pdf,png]);
        Save();
        Save();
        store=new LedgerStore(path);
        var saved=store.Book.Bills.Single();
        check(saved.Version==2 && saved.Tags=="旅途 报销 Travel" && saved.AttachmentCount==2 &&
            store.Book.Query(tag:"travel",note:"啡").Single()==saved && !store.Book.Query(tag:"报").Any(),"标签规范化、组合精确筛选及重开防重");
        check(store.FilesFor(saved)[1].Data.SequenceEqual(png.Data),"附件顺序及原始字节");
        reject(()=>store.SaveWithFiles(saved,Guid.NewGuid(),2,"",[new("发票.pdf",png.Data)]),"拒绝扩展名与内容不符的附件");
        reject(()=>store.SaveWithFiles(saved,Guid.NewGuid(),2,"",Enumerable.Repeat(pdf,6).ToArray()),"限制单笔附件数量");
        reject(()=>store.SaveWithFiles(saved,Guid.NewGuid(),2,new string('长',25),[]),"拒绝过长标签");
        reject(()=>store.SaveWithFiles(saved,Guid.NewGuid(),1,"",[]),"拒绝旧版本覆盖附件");
        store.Recategorize([saved],"其他支出");
        var edited=store.Book.Bills.Single();
        store.Save(edited,Guid.NewGuid(),edited.Version,true);
        var removed=store.DeletedBills().Single();
        store.RestoreBill(removed.Id,removed.Version);
        var back=store.Book.Bills.Single();
        check(back.Tags==saved.Tags && store.FilesFor(back).Length==2 && back.Category=="其他支出","批量改分类与回收站保留标签和附件");
        var copy=back with {Id=Guid.NewGuid()};
        store.SaveWithFiles(copy,Guid.NewGuid(),0,copy.Tags,[]);
        check(store.Book.Find(copy.Id)!.AttachmentCount==0 && store.Book.Balance(cash)==17500,"复制仅带标签，金额独立记账");
        var key=Guid.NewGuid().ToString();
        store.Protect(key);
        var backup=store.Backup();
        store.SaveWithFiles(back,Guid.NewGuid(),back.Version,"",[]);
        check(new LedgerStore(path,password:key).Book.Find(back.Id) is {Tags:"",AttachmentCount:0},"移除标签及附件");
        store.Restore(backup,(_,_)=>true,password:key);
        store=new LedgerStore(path,password:key);
        check(store.FilesFor(store.Book.Find(back.Id)!).First().Data.SequenceEqual(pdf.Data) &&
            store.Book.Query(tag:"报销").Count()==2,"加密备份恢复附件与标签");
        store.Restore(legacy,(_,_)=>true);
        check(store.Book.Bills.Single() is {Tags:"",AttachmentCount:0},"恢复旧版账本不残留附件");
    }
}
