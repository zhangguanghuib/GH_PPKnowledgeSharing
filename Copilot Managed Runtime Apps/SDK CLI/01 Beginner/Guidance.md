* [learn.microsoft.com/en-us/copilot/managed-runtime/developer/apps/quickstart-managed-apps-cli?view=o365-worldwide](https://learn.microsoft.com/en-us/copilot/managed-runtime/developer/apps/quickstart-managed-apps-cli?view=o365-worldwide)
* npm i -g @microsoft/cmr-cli
* ms --version
* ms auth login
* ms app create hello-world --display-name "Hello World"
* cd hellow-world
* npm install
* ms app dev
* ms connector list --search "sharepoint"

![1797062581540](image/Guidance/1797062581540.png)

* ![1797062707086](image/Guidance/1797062707086.png)
* ms app add data-source --connector office365users

![1797063147762](image/Guidance/1797063147762.png)

* ![1797063474014](image/Guidance/1797063474014.png)

**Create an app to visualize my organization's hierarchy as represented in the Microsoft Entra. Show the hierarchy as a display tree with the leader of the company at the top, with their direct reports below. Add a layer for each level of employees. The tree initially shows the top two layers. When a person is selected, the app refreshes to show who reports to them.**

**For each user, include a "view profile" button. When clicked, show full name, title, work location, email, and phone number.**
