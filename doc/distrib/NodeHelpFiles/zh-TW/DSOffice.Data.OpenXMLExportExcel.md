## 深入資訊
Data.OpenXMLExportExcel 使用 OpenXML 標準將資料寫入 Microsoft Excel。此版本的 Excel 節點不需要在電腦上安裝 Excel。overWrite 和 writeAsString 是有預設值的可選輸入。overWrite 會取代 Excel 檔案中所有的內容，writeAsString 會強制所有資料以字串呈現。

showOpenLink is an optional input that is off by default. When it is set to true, the Dynamo desktop app shows a notice after the graph has run, with a link to each file that was saved. Click a link to open that file in its default program, usually Excel. If more than one file was saved, up to five links are shown, with a count of any others, followed by an Open all link that opens every file. The notice stays until you close it, and files saved by later runs are added to it. The notice is not shown in Dynamo Player or when the graph is run from the command line. Links are offered only for files saved as .xlsx, .xlsm, .xltx or .xltm; with any other extension the data is still written, but no link is shown.

The file must be closed in Excel when the node runs, because Excel locks files that are open. If the file is still open, the node shows a warning asking you to close it, and the data is not written. In Automatic run mode, the notice appears again after each run that saves a file, so close the file in Excel before you change the graph again.
___
## Example File

![Data.OpenXMLExportExcel](./DSOffice.Data.OpenXMLExportExcel_img.png)
