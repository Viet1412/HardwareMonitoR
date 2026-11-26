using System.IO;
using System.Windows;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    // The one native Windows dialog of the app: the Save dialog of the screenshot (PNG only), so the whole file system can be
    // browsed. Every other dialog is drawn by the app itself (the NoNativeDialogs test allows this file only).
    internal static class SaveDialog
    {
        // The chosen path (always ending in .png), or null when cancelled.
        public static string? AskPng(Window owner, string folder, string fileName)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save screenshot",
                Filter = "PNG image (*.png)|*.png",
                DefaultExt = ScreenshotRules.Extension,
                AddExtension = true,
                OverwritePrompt = true,
                CheckPathExists = true,
                FileName = fileName,
            };
            if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
            bool? ok = dialog.ShowDialog(owner);
            return ok == true ? ScreenshotRules.EnsurePng(dialog.FileName) : null;
        }
    }
}
