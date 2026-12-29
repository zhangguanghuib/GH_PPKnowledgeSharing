var AccountAgentPane = (function () {
  "use strict";

  var appId = "3a86978c-6200-f211-a2d0-000d3a80a2d2";
  var paneId = "account-pytorch-agent";
  var opening;
  var addressParts = ["name", "line1", "line2", "line3", "city", "stateorprovince", "postalcode", "country", "county", "postofficebox"];
  var fields = ["name", "telephone1", "websiteurl"];
  [1, 2].forEach(function (number) {
    addressParts.forEach(function (part) { fields.push("address" + number + "_" + part); });
  });

  function registerContext(formContext) {
    var instance = {};
    var revision = 0;
    var snapshot;

    function update(context) {
      var form = context ? context.getFormContext() : formContext;
      var values = {};
      fields.forEach(function (name) {
        var attribute = form.getAttribute(name);
        if (attribute) values[name] = attribute.getValue();
      });
      snapshot = {
        instance: instance,
        revision: ++revision,
        id: form.data.entity.getId().replace(/[{}]/g, "").toLowerCase(),
        values: values
      };
    }

    update();
    fields.forEach(function (name) {
      var attribute = formContext.getAttribute(name);
      if (attribute) attribute.addOnChange(update);
    });
    formContext.data.entity.addOnPostSave(update);

    window.top.AccountAgentContext = {
      getSnapshot: function () {
        var page = window.top.Xrm.Utility.getPageContext().input;
        var pageId = (page.entityId || "").replace(/[{}]/g, "").toLowerCase();
        if (page.pageType !== "entityrecord" || page.entityName !== "account" || pageId !== snapshot.id) {
          throw new Error("Open an Account form before sending a message.");
        }
        return snapshot;
      }
    };
  }

  async function open(formContext, selectPane, registerFormContext) {
    try {
      if (formContext.data.entity.getEntityName() !== "account") return;
      var properties = await Xrm.Utility.getGlobalContext().getCurrentAppProperties();
      if (properties.appId.replace(/[{}]/g, "").toLowerCase() !== appId) return;
      if (!Xrm.App.sidePanes) throw new Error("App side panes are not available in this client.");
      if (registerFormContext) registerContext(formContext);
      if (opening) {
        var pendingPane = await opening;
        if (selectPane && pendingPane) pendingPane.select();
        else if (selectPane) await open(formContext, true, false);
        return;
      }
      var existingPane = Xrm.App.sidePanes.getPane(paneId);
      if (existingPane) {
        if (selectPane) existingPane.select();
        return;
      }
      opening = (async function () {
        var pane = await Xrm.App.sidePanes.createPane({
          title: "PyTorch Agent",
          paneId: paneId,
          canClose: true,
          width: 400
        });
        try {
          await pane.navigate({
            pageType: "webresource",
            webresourceName: "crd96_accountagent_chat.html"
          });
        } catch (error) {
          if (!Xrm.App.sidePanes.getPane(paneId)) return;
          pane.close();
          throw error;
        }
        return pane;
      }());
      try {
        var pane = await opening;
        if (selectPane && pane) pane.select();
      } finally {
        opening = undefined;
      }
    } catch (error) {
      console.error("Could not open the PyTorch Agent side pane.", error);
      await Xrm.Navigation.openErrorDialog({
        message: "Could not open the PyTorch Agent side pane.",
        details: String(error)
      });
    }
  }

  function onLoad(executionContext) {
    return open(executionContext.getFormContext(), false, true);
  }

  function openFromCommand(primaryControl) {
    return open(primaryControl, true, false);
  }

  return { onLoad: onLoad, openFromCommand: openFromCommand };
}());
