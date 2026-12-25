using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace LocalPilot {
// Explains an incomplete download or a missing Windows component before the app opens.
// Only looks for files. It never downloads, installs or opens a website.
internal static class Ready {
    internal const string RuntimeLink="https://aka.ms/vs/17/release/vc_redist.x64.exe";
    static readonly string[] parts={"NAudio.Core.dll","NAudio.WinMM.dll",@"Speech\Voice.exe",@"Speech\onnxruntime.dll",@"Speech\Models\nemo80.onnx",
        @"Speech\Models\en\model.int8.onnx",@"Speech\Models\hi\model.int8.onnx",@"Speech\Models\gu\model.int8.onnx",
        @"Language\Match.exe",@"Language\onnxruntime.dll",@"Language\model.onnx",@"Brain\llama-completion.exe",@"Brain\llama.dll",@"Brain\qwen.gguf"};
    static readonly string[] runtime={"vcruntime140.dll","vcruntime140_1.dll","msvcp140.dll","msvcp140_1.dll"};

    internal static string MissingPart(string home,Func<string,bool> exists){
        return parts.FirstOrDefault(p=>!exists(Path.Combine(home,p)));
    }
    internal static bool HasRuntime(string system,Func<string,bool> exists){
        return runtime.All(d=>exists(Path.Combine(system,d)));
    }
    // False means the app cannot work at all. A missing runtime still leaves typed commands usable.
    internal static bool Check(){
        string gone=MissingPart(AppDomain.CurrentDomain.BaseDirectory,File.Exists);
        if(gone!=null){
            MessageBox.Show("Some LocalPilot files are missing.\n\nIf you opened LocalPilot from inside the ZIP file, close it, right-click the ZIP, choose Extract All, then open LocalPilot.exe in the new folder.\n\nFirst missing file: "+gone,
                "LocalPilot",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
        if(!HasRuntime(Environment.SystemDirectory,File.Exists))
            MessageBox.Show("Speech and answers need the Microsoft Visual C++ runtime, which is not on this PC.\n\nInstall it from Microsoft, then open LocalPilot again:\n"+RuntimeLink+
                "\n\nPress Ctrl+C to copy this message. You can still type simple commands without it.","LocalPilot",MessageBoxButtons.OK,MessageBoxIcon.Information);
        return true;
    }
}
}
