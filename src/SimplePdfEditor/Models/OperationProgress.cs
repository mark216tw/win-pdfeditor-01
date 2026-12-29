namespace Com.Mark.SimplePdfEditor.Models;

/// <summary>長時間作業的進度：已完成與總頁（檔）數。</summary>
public readonly record struct OperationProgress(int Completed, int Total);
