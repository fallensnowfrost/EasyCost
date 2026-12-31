using EasyCost.Domain;

namespace EasyCost.Infrastructure;

public sealed partial class LedgerStore
{
    // A new loan, its initial posting and its terms must commit together.
    public void OpenFinance(Account account,long principal,long limit,int reminder,Guid? cash,
        int months,DateOnly firstDue,string category)
    {
        if(!Finance.IsManaged(account.Type) || account.Opening!=0 || principal<0)
            throw new ArgumentException("请检查财务账户与金额。");
        Write((next,tx)=>{
            var data=ReadPlans(tx.Connection!,tx);
            var credit=Finance.IsCredit(account.Type);
            if(credit)
            {
                if(principal>limit) throw new ArgumentException("初始欠款超过额度，请核对。");
                data=data with {Credit=[..data.Credit,new(account.Id,limit,reminder)]};
            }
            else
            {
                if(firstDue<account.Start) throw new ArgumentException("首期日期不能早于发生日期。");
                data=data with {Repayments=[..data.Repayments,new(account.Id,principal,months,firstDue)]};
            }
            PutPlans(tx,data);
            InsertAccount(next,tx,account);
            if(principal==0) return;
            var posting=new Bill(Guid.NewGuid(),Kind.Expense,principal,account.Id,null,account.Start,null,
                credit?"余额校准":category,credit?"初始欠款":account.Name,default);
            if(account.Type is "借入" or "借出")
            {
                var other=next.Accounts.SingleOrDefault(a=>a.Id==cash && !Finance.IsManaged(a.Type))
                    ?? throw new ArgumentException("请选择实际收付款账户。");
                bool borrow=account.Type=="借入";
                posting=posting with {Kind=Kind.Transfer,AccountId=borrow?account.Id:other.Id,
                    Destination=borrow?other.Id:account.Id,Category=""};
            }
            else if(!credit && posting.IsAdjustment) throw new ArgumentException("请选择消费分类。");
            SaveCore(next,tx,posting,Guid.NewGuid());
        });
    }

    public void PayPrincipal(Guid accountId,Guid cashId,long amount,DateOnly date,Guid request)
    {
        Write((next,tx)=>{
            var account=next.Accounts.SingleOrDefault(a=>a.Id==accountId && Finance.IsManaged(a.Type));
            if(account==null || !next.Accounts.Any(a=>a.Id==cashId && !Finance.IsManaged(a.Type)))
                throw new ArgumentException("请选择有效的财务账户及收付款账户。");
            var available=Finance.Outstanding(account,next.Balance(account));
            if(amount<=0 || amount>available || amount>Finance.Outstanding(account,next.BalanceAt(account,date)))
                throw new ArgumentException("金额须大于零，且不能超过当日及当前的未结本金。");
            var collect=account.Type=="借出";
            var bill=new Bill(Guid.NewGuid(),Kind.Transfer,amount,collect?accountId:cashId,
                collect?cashId:accountId,date,null,"",collect?"收回借款":"偿还本金",default);
            SaveCore(next,tx,bill,request);
        },request);
    }
}
