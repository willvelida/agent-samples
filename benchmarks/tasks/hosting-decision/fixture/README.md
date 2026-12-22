# Report generator

- A container that starts when a message arrives on an Azure Service Bus queue.
- One report takes 20 to 40 minutes to generate.
- There are about 5 reports a day, so it is idle most of the time. It must cost close to nothing while idle.
- The team is two developers with no Kubernetes experience.
