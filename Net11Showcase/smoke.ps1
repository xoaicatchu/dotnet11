# Gọi thật các endpoint khi app đang chạy ở :5080. In status + body (cắt ngắn).
$h = 'http://localhost:5080'
# PowerShell 5.1 làm mất dấu " khi truyền JSON cho exe ngoài => ghi body ra file rồi dùng --data-binary @file
$tmp = Join-Path $env:TEMP 'net11smoke'; New-Item -ItemType Directory -Force $tmp | Out-Null
$n = 0
function J([string]$json) { $script:n++; $f = Join-Path $tmp "b$script:n.json"; [IO.File]::WriteAllText($f, $json); return "@$f" }
function Call($name, [string[]]$curlArgs) {
  "---- $name"
  $out = & curl.exe -s -i --max-time 8 @curlArgs 2>&1 | Out-String
  if ($out.Length -gt 1500) { $out = $out.Substring(0, 1500) + "...(cut)" }
  $out
}
Call 'union 200'          @("$h/api/products/1")
Call 'union 404'          @("$h/api/products/999")
Call 'union 410'          @("$h/api/products/4")
Call 'union raw'          @("$h/api/products/4/raw")
Call 'cart id'            @('-X','POST',"$h/api/products/cart",'-H','Content-Type: application/json','--data-binary',(J '{"product":2,"quantity":2}'))
Call 'cart sku'           @('-X','POST',"$h/api/products/cart",'-H','Content-Type: application/json','--data-binary',(J '{"product":"LP-001","quantity":1}'))
Call 'QUERY search'       @('-X','QUERY',"$h/api/products/search",'-H','Content-Type: application/json','--data-binary',(J '{"maxPrice":40000000,"tags":["ULTRABOOK"]}'))
Call 'maxby'              @("$h/api/products/most-reviewed")
Call 'split query'        @("$h/api/products/with-reviews")
Call 'async validation'   @('-X','POST',"$h/api/users",'-H','Content-Type: application/json','-H','Accept-Language: vi','--data-binary',(J '{"name":"A","email":"an@example.com","address":{"city":""}}'))
Call 'binding error'      @('-X','POST',"$h/api/users",'-H','Content-Type: application/json','-H','X-Tenant-Id: acme','-d','{"name":')
Call 'full join'          @("$h/api/users/reconciliation")
Call 'closed timeline'    @("$h/api/orders/1/timeline")
Call 'jsonl zstd'         @("$h/api/orders/export.jsonl",'-H','Accept-Encoding: zstd','-D','-','-o','NUL','-w','size=%{size_download}')
Call 'json zstd'          @("$h/api/products/with-reviews",'-H','Accept-Encoding: zstd','-D','-','-o','NUL','-w','size=%{size_download}')
Call 'json gzip'          @("$h/api/products/with-reviews",'-H','Accept-Encoding: gzip','-D','-','-o','NUL','-w','size=%{size_download}')
Call 'sse (3s)'           @('-N','--max-time','3',"$h/api/orders/events")
Call 'csrf same-origin'   @('-X','POST',"$h/forms/newsletter",'-H','Sec-Fetch-Site: same-origin','-d','email=a@b.c')
Call 'csrf cross-site'    @('-X','POST',"$h/forms/newsletter",'-H','Sec-Fetch-Site: cross-site','-H','Origin: https://evil.example','-d','email=a@b.c')
Call 'webhook optout'     @('-X','POST',"$h/webhooks/payment",'-H','Sec-Fetch-Site: cross-site','-d','txnRef=T1&signature=x')
Call 'health'             @("$h/health")
Call 'catalog page'       @("$h/catalog")
Call 'contact page'       @("$h/contact")
Call 'openapi'            @("$h/openapi/v1.json",'-o',"$PSScriptRoot\logs\openapi.json",'-w','%{http_code}')
