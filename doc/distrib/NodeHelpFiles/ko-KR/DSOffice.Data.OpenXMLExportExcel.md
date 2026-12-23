## 상세
Data.OpenXMLExportExcel은 OpenXML 표준을 사용하여 Microsoft Excel에 데이터를 씁니다. Excel 노드의 이 버전의 경우 Excel을 컴퓨터에 설치할 필요가 없습니다. overWrite 및 writeAsString은 기본값이 있는 선택적 입력입니다. overWrite는 Excel 파일의 모든 컨텐츠를 대체하고 writeAsString은 모든 데이터를 문자열 표현으로 강제로 변환합니다.

showOpenLink is an optional input that is off by default. When it is set to true, the Dynamo desktop app shows a notice after the graph has run, with a link to each file that was saved. Click a link to open that file in its default program, usually Excel. If more than one file was saved, up to five links are shown, with a count of any others, followed by an Open all link that opens every file. The notice stays until you close it, and files saved by later runs are added to it. The notice is not shown in Dynamo Player or when the graph is run from the command line. Links are offered only for files saved as .xlsx, .xlsm, .xltx or .xltm; with any other extension the data is still written, but no link is shown.

The file must be closed in Excel when the node runs, because Excel locks files that are open. If the file is still open, the node shows a warning asking you to close it, and the data is not written. In Automatic run mode, the notice appears again after each run that saves a file, so close the file in Excel before you change the graph again.
___
## Example File

![Data.OpenXMLExportExcel](./DSOffice.Data.OpenXMLExportExcel_img.png)
