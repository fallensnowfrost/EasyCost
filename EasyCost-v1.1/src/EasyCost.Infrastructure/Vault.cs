using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace EasyCost.Infrastructure;

public sealed partial class LedgerStore
{
    private static ReadOnlySpan<byte> Magic=>"ECVAULT1"u8;
    private byte[]? key;
    private byte[]? salt;
    public bool Protected=>key!=null;
    [DllImport("winsqlite3.dll")] static extern IntPtr sqlite3_serialize(IntPtr db,string schema,out long length,uint flags);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_deserialize(IntPtr db,string schema,IntPtr data,long size,long capacity,uint flags);
    [DllImport("winsqlite3.dll")] static extern IntPtr sqlite3_malloc(int length);
    [DllImport("winsqlite3.dll")] static extern void sqlite3_free(IntPtr data);

    public static bool Encrypted(string path)
    {
        if(!File.Exists(path)) return false;
        using var stream=File.OpenRead(path);
        Span<byte> header=stackalloc byte[8];
        return stream.Read(header)==8 && header.SequenceEqual(Magic);
    }

    private static byte[] Derive(string password,byte[] salt)=>
        Rfc2898DeriveBytes.Pbkdf2(password,salt,600000,HashAlgorithmName.SHA256,32);
    public bool Matches(string password)
    {
        if(key==null) return false;
        var candidate=Derive(password,salt!);
        try { return CryptographicOperations.FixedTimeEquals(key,candidate); }
        finally { CryptographicOperations.ZeroMemory(candidate); }
    }

    private static SqliteConnection Decode(byte[] data,byte[] secret)
    {
        if(data.Length<=52) throw new InvalidDataException();
        var clear=new byte[data.Length-52];
        using var aes=new AesGcm(secret,16);
        aes.Decrypt(data.AsSpan(24,12),data.AsSpan(52),data.AsSpan(36,16),clear,data.AsSpan(0,24));
        var db=Plain(":memory:",SqliteOpenMode.Memory);
        try
        {
            var ptr=sqlite3_malloc(clear.Length);
            if(ptr==IntPtr.Zero) throw new OutOfMemoryException();
            Marshal.Copy(clear,0,ptr,clear.Length);
            if(sqlite3_deserialize(db.Handle!.DangerousGetHandle(),"main",ptr,clear.Length,clear.Length,3)!=0)
                throw new InvalidDataException();
            using var cmd=db.CreateCommand();
            cmd.CommandText="PRAGMA temp_store=MEMORY; PRAGMA journal_mode=MEMORY; PRAGMA foreign_keys=ON";
            cmd.ExecuteNonQuery();
            return db;
        }
        catch {db.Dispose();throw;}
        finally {CryptographicOperations.ZeroMemory(clear);}
    }

    private SqliteConnection Open(string path,SqliteOpenMode mode,string? password=null)
    {
        if(!Encrypted(path))
        {
            if(path==file && Protected) throw new InvalidDataException();
            return Plain(path,mode);
        }
        var bytes=File.ReadAllBytes(path);
        var header=bytes.AsSpan(8,16).ToArray();
        if(password!=null)
        {
            var derived=Derive(password,header);
            var db=Decode(bytes,derived);
            if(path==file) {key=derived;salt=header;}
            else CryptographicOperations.ZeroMemory(derived);
            return db;
        }
        if(key==null || !header.SequenceEqual(salt!)) throw new CryptographicException();
        return Decode(bytes,key);
    }

    private static void Seal(SqliteConnection db,string path,byte[] secret,byte[] salt,bool validate=false)
    {
        var ptr=sqlite3_serialize(db.Handle!.DangerousGetHandle(),"main",out var size,0);
        if(ptr==IntPtr.Zero) throw new InvalidDataException();
        var clear=new byte[checked((int)size)];
        try {Marshal.Copy(ptr,clear,0,clear.Length);}
        finally {sqlite3_free(ptr);}
        var data=new byte[checked(52+clear.Length)];
        Magic.CopyTo(data);
        salt.CopyTo(data,8);
        RandomNumberGenerator.Fill(data.AsSpan(24,12));
        using var aes=new AesGcm(secret,16);
        try {aes.Encrypt(data.AsSpan(24,12),clear,data.AsSpan(52),data.AsSpan(36,16),data.AsSpan(0,24));}
        finally {CryptographicOperations.ZeroMemory(clear);}
        if(validate)
        {
            using var check=Decode(data,secret);
            using var tx=check.BeginTransaction();
            Read(check,tx);
            tx.Commit();
        }
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            stream.Write(data);
            stream.Flush(true);
        }
        File.Move(temp,path,true);
    }

    private void FlushVault(SqliteConnection db)
    {
        if(key!=null) Seal(db,file,key,salt!);
    }

    public void Protect(string password)
    {
        if(Protected || password.Trim().Length<10) throw new ArgumentException("密码至少 10 位。");
        var newSalt=RandomNumberGenerator.GetBytes(16);
        var secret=Derive(password,newSalt);
        using var memory=Plain(":memory:",SqliteOpenMode.Memory);
        using(var db=Open(file,SqliteOpenMode.ReadWrite))
        {
            if(Scalar(db,null,"SELECT revision FROM ledger_state WHERE id=1")!=revision)
                throw new InvalidOperationException();
            db.BackupDatabase(memory);
        }
        Seal(memory,file,secret,newSalt,true);
        salt=newSalt;
        key=secret;
        state=state with {Owner=Guid.NewGuid(),Slots=[]};
    }
}
