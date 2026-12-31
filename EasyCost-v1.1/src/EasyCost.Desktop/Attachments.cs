using EasyCost.Domain;
using EasyCost.Infrastructure;
using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private static string BillSubtitle(Bill bill)
    {
        string count=bill.AttachmentCount==0?"":$"附件 {bill.AttachmentCount}   ";
        string labels=bill.Tags.Length==0?"":"#"+string.Join("  #",bill.TagNames)+"   ";
        return count+labels+bill.Note;
    }

    private void AddFileEditor(StackPanel body,TextBox tags,List<BillFile> files,Action changed)
    {
        var frequent=book.Bills.Where(b=>b.Tags.Length>0).SelectMany(b=>b.TagNames)
            .GroupBy(t=>t,StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>g.Count()).Take(6);
        var suggestions=new WrapPanel();
        foreach(var group in frequent)
        {
            var name=group.Key;
            suggestions.Children.Add(ToolButton("#"+name,()=>PlanAction(()=>{
                tags.Text=Bill.NormalizeTags(tags.Text+" "+name);
            })));
        }
        body.Children.Add(suggestions);
        var panel=new StackPanel {Margin=new Thickness(0,8,0,0)};
        body.Children.Add(panel);
        void Render()
        {
            panel.Children.Clear();
            panel.Children.Add(CaptionText($"凭证附件   {files.Count}/{BillFile.MaxFiles}   ·   PNG、JPEG、PDF，每个最多 8 MB",13,muted));
            foreach(var file in files)
            {
                var row=FileRow(file);
                var remove=ToolButton("移除",()=>{
                    files.Remove(file);
                    changed();
                    Render();
                });
                DockPanel.SetDock(remove,Dock.Right);
                row.Children.Insert(0,remove);
                panel.Children.Add(row);
            }
            if(files.Count<BillFile.MaxFiles) panel.Children.Add(ToolButton("添加图片或发票",()=>PlanAction(()=>{
                var picker=new OpenFileDialog {Filter="图片与发票|*.png;*.jpg;*.jpeg;*.pdf",Multiselect=true};
                if(picker.ShowDialog(this)!=true) return;
                if(picker.FileNames.Length+files.Count>BillFile.MaxFiles)
                    throw new ArgumentException("每笔最多添加 5 个附件。");
                var added=picker.FileNames.Select(BillFile.FromPath).ToArray();
                files.AddRange(added);
                changed();
                Render();
            })));
        }
        Render();
    }

    private DockPanel FileRow(BillFile file)
    {
        var row=new DockPanel {Margin=new Thickness(0,6,0,0)};
        var button=ToolButton(file.Name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)?"另存":"预览",
            ()=>PlanAction(()=>PreviewFile(file)));
        DockPanel.SetDock(button,Dock.Right);
        row.Children.Add(button);
        row.Children.Add(CaptionText($"{file.Name}   {Math.Ceiling(file.Data.Length/1024d):N0} KB",13,muted));
        return row;
    }

    private void ViewBillFiles(Bill bill)
    {
        var files=store.FilesFor(bill);
        var sheet=ToolSheet("凭证附件",out var panel,490);
        panel.Children.Add(CaptionText("图片可直接预览。PDF 请另存后查看，另存文件不受账本密码保护。",13,muted));
        foreach(var file in files) panel.Children.Add(FileRow(file));
        sheet.Open();
    }

    private void PreviewFile(BillFile file)
    {
        void Save()
        {
            var ext=Path.GetExtension(file.Name);
            var picker=new SaveFileDialog {FileName=file.Name,Filter=$"未加密的附件副本|*{ext}",DefaultExt=ext};
            if(picker.ShowDialog(this)!=true) return;
            if(!string.Equals(Path.GetExtension(picker.FileName),ext,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请保留原附件格式。");
            var tmp=picker.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllBytes(tmp,file.Data);
                File.Move(tmp,picker.FileName,true);
            }
            finally {File.Delete(tmp);}
        }
        if(file.Name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)){Save();return;}
        using var stream=new MemoryStream(file.Data,false);
        var frame=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        if((long)frame.PixelWidth*frame.PixelHeight>50000000)
        {
            if(Review(this,"图片较大","图片超过 5000 万像素，是否另存未加密的副本？","另存")) Save();
            return;
        }
        using var source=new MemoryStream(file.Data,false);
        var bitmap=new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.StreamSource=source;
        if(frame.PixelWidth>=frame.PixelHeight) bitmap.DecodePixelWidth=Math.Min(1500,frame.PixelWidth);
        else bitmap.DecodePixelHeight=Math.Min(1500,frame.PixelHeight);
        bitmap.EndInit();
        bitmap.Freeze();
        var sheet=ToolSheet("图片预览",out var panel,580);
        panel.Children.Add(new Image {Source=bitmap,Stretch=Stretch.Uniform,MaxHeight=390});
        panel.Children.Add(CaptionText(file.Name,14,muted));
        panel.Children.Add(ToolButton("另存未加密副本",()=>PlanAction(Save)));
        sheet.Open();
    }
}
