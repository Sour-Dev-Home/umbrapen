- URL: https://aws.amazon.com/ec2/instance-types/mac/ ; https://aws.amazon.com/ec2/dedicated-hosts/pricing/ ;
  https://b0.p.awsstatic.com/pricing/2.0/meteredUnitMaps/ec2/USD/current/dedicatedhost-ondemand.json (the price map
  the pricing page loads; prices are not in the page's static text)
- Read: 2026-12-21
- Licence: quoted for review (Amazon Web Services)
- Commit: n/a

## Excerpts (verbatim)

EC2 Mac page:
> Billing for EC2 Mac instances is per second with a 24-hour minimum allocation period ... to comply with the Apple
> macOS Software License Agreement.

> At the end of the 24-hour minimum allocation period, the host can be released at any time

Dedicated Hosts pricing page:
> On-Demand EC2 Mac Dedicated Hosts have a minimum host allocation and billing duration of 24 hours.

## Price map, region "US East (N. Virginia)", On-Demand Dedicated Host, USD per hour

Command: `curl -s --compressed <price-map URL>` then a Python filter on keys containing "mac".

```
OnDemand Dedicated Host mac2 General purpose 0.6500000000
OnDemand Dedicated Host mac2-m2 General purpose 0.8780000000
OnDemand Dedicated Host mac1 General purpose 1.0830000000
OnDemand Dedicated Host mac2-m2pro General purpose 1.5600000000
OnDemand Dedicated Host mac2-m1ultra General purpose 5.0000000000
```
(mac2 = M1 Mac mini per the AWS instance-type naming; the price map itself only gives the family key.)
