// Tesseract.js 6.0.1 loads {code,data} into its local filesystem, but its
// initialize handler joins the data buffers instead of the installed names.
// Normalize just that second message before dispatch to the upstream listener.
self.addEventListener("message",({data})=>{
    if (data?.action==="initialize" && Array.isArray(data.payload?.langs))
        data.payload.langs=data.payload.langs.map(lang=>typeof lang==="string" ? lang : lang.code);
});
importScripts("./worker.min.js");
