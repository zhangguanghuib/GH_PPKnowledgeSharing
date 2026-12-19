(() => {
    "use strict";

    const accountId = "f0cf3d7c-09a9-f111-aaab-000d3a13a7d5";
    const fetchXml = `<fetch top="1"><entity name="account"><attribute name="accountid"/><filter><condition attribute="accountid" operator="eq" value="${accountId}"/></filter></entity></fetch>`;
    const api = new URL("/api/data/v9.2/", window.location.origin);
    const exportButton = document.getElementById("export");
    const cleanupButton = document.getElementById("cleanup");
    const exportStatus = document.getElementById("export-status");
    const cleanupStatus = document.getElementById("cleanup-status");
    const noteId = document.getElementById("note-id");
    const preview = document.getElementById("csv");
    const download = document.createElement("a");
    download.textContent = "Download CSV";
    download.hidden = true;
    preview.after(download);
    let annotationId;
    let cleanupAccepted = false;

    async function request(path, payload) {
        const response = await fetch(new URL(path, api), {
            method: payload === undefined ? "GET" : "POST",
            credentials: "same-origin",
            cache: "no-store",
            headers: {
                Accept: "application/json",
                "Content-Type": "application/json; charset=utf-8",
                "OData-Version": "4.0",
                "OData-MaxVersion": "4.0"
            },
            body: payload === undefined ? undefined : JSON.stringify(payload)
        });
        if (!response.ok) {
            const text = await response.text();
            let detail;
            try {
                detail = JSON.parse(text)?.error?.message;
            } catch (error) {
                if (!(error instanceof SyntaxError)) throw error;
            }
            const failure = new Error(`HTTP ${response.status}${typeof detail === "string" ? `: ${detail}` : ""}`);
            failure.status = response.status;
            throw failure;
        }
        return response.status === 204 ? undefined : response.json();
    }

    exportButton.addEventListener("click", async () => {
        exportButton.disabled = true;
        cleanupButton.disabled = true;
        cleanupAccepted = false;
        noteId.textContent = "Not returned yet";
        preview.hidden = true;
        preview.textContent = "";
        if (download.hasAttribute("href")) {
            URL.revokeObjectURL(download.href);
            download.removeAttribute("href");
            download.hidden = true;
        }
        exportStatus.textContent = "Running export...";
        cleanupStatus.textContent = "Waiting for an AnnotationId from export.";
        try {
            const result = await request("aia_ExportDataUsingFetchXmlToAnnotation", { FetchXml: fetchXml });
            const id = result?.AnnotationId;
            if (typeof id !== "string" || !/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id) ||
                id === "00000000-0000-0000-0000-000000000000") {
                throw new Error("The export did not return a valid AnnotationId.");
            }
            annotationId = id;
            noteId.textContent = annotationId;
        } catch (error) {
            exportStatus.textContent = `Export not verified: ${error.message} Check Dataverse before rerunning; a note may have been created.`;
            return;
        }

        try {
            const note = await request(`annotations(${annotationId})?$select=filename,mimetype,documentbody`);
            const bytes = Uint8Array.from(atob(note.documentbody), character => character.charCodeAt(0));
            const csv = new TextDecoder("utf-8", { fatal: true }).decode(bytes);
            const normalizedCsv = csv.replace(/\r\n/g, "\n").replace(/\n$/, "");
            if (note.filename !== "exportdatausingfetchxml.csv" || note.mimetype !== "text/csv" ||
                normalizedCsv.toLowerCase() !== `"accountid"\n"${accountId}"`) {
                throw new Error("The note did not contain the expected one-row Account CSV.");
            }
            download.href = URL.createObjectURL(new Blob([bytes], { type: note.mimetype }));
            download.download = note.filename;
            download.hidden = false;
            preview.textContent = csv;
            preview.hidden = false;
            exportStatus.textContent = "Export succeeded. Verified the CSV contains only the fixture Account ID.";
        } catch (error) {
            exportStatus.textContent = `Export returned a note ID, but CSV verification failed: ${error.message}`;
        } finally {
            cleanupStatus.textContent = "Ready to delete only the note shown above.";
            cleanupButton.disabled = false;
        }
    });

    cleanupButton.addEventListener("click", async () => {
        if (!annotationId) return;
        cleanupButton.disabled = true;
        cleanupStatus.textContent = cleanupAccepted ? "Checking note removal..." : "Running cleanup...";
        try {
            if (!cleanupAccepted) {
                await request("aia_CleanupExportedDataAnnotations", { AnnotationId: annotationId });
                cleanupAccepted = true;
                cleanupButton.textContent = "Recheck note removal";
            }
            try {
                await request(`annotations(${annotationId})?$select=annotationid`);
                throw new Error("The note is still readable.");
            } catch (error) {
                if (error.status !== 404) throw error;
            }
            cleanupStatus.textContent = "Cleanup succeeded. Dataverse confirmed the note is gone.";
            annotationId = undefined;
            cleanupButton.textContent = "Delete export note";
            exportButton.disabled = false;
        } catch (error) {
            cleanupStatus.textContent = cleanupAccepted
                ? `Cleanup was accepted, but note removal is not verified: ${error.message}`
                : `Cleanup was not confirmed: ${error.message} The export note ID is retained above.`;
            cleanupButton.disabled = false;
        }
    });

    exportStatus.textContent = "Ready to export one fixture Account ID.";
    exportButton.disabled = false;
})();
