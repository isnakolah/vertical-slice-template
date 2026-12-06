package main

import (
    "github.com/pulumi/pulumi/sdk/v3/go/pulumi"
    "github.com/pulumi/pulumi-azure-native-sdk/resources"
    "github.com/pulumi/pulumi-azure-native-sdk/sql"
    "github.com/pulumi/pulumi-azure-native-sdk/web"
)

type CloudDatabase interface {
    ConnectionString() pulumi.StringOutput
}

type AzureDatabase struct {
    connStr pulumi.StringOutput
}

func NewAzureDatabase(ctx *pulumi.Context, name string, rgName pulumi.StringInput, adminPassword pulumi.StringInput) (*AzureDatabase, error) {
    server, err := sql.NewServer(ctx, name+"-sql", &sql.ServerArgs{
        ResourceGroupName:          rgName,
        AdministratorLogin:         pulumi.String("admin"),
        AdministratorLoginPassword: adminPassword,
        Version:                    pulumi.String("12.0"),
    })
    if err != nil {
        return nil, err
    }

    db, err := sql.NewDatabase(ctx, name+"-db", &sql.DatabaseArgs{
        ResourceGroupName: rgName,
        ServerName:        server.Name,
        Sku: &sql.SkuArgs{
            Name: pulumi.String("Basic"),
        },
    })
    if err != nil {
        return nil, err
    }

    connStr := pulumi.Sprintf(
        "Server=tcp:%s.database.windows.net;Database=%s;User ID=admin;Password=%s;",
        server.Name,
        db.Name,
        adminPassword,
    )

    return &AzureDatabase{connStr: connStr}, nil
}

func (ad *AzureDatabase) ConnectionString() pulumi.StringOutput {
    return ad.connStr
}

func main() {
    pulumi.Run(func(ctx *pulumi.Context) error {
        // Configuration
        cfg := ctx.Config()
        // Set with: pulumi config set --secret sqlAdminPassword <password>
        sqlAdminPassword := cfg.RequireSecret("sqlAdminPassword")
        
        // Resource Group
        rg, err := resources.NewResourceGroup(ctx, "verticalslice-rg", &resources.ResourceGroupArgs{
            Location: pulumi.String("WestUS"),
        })
        if err != nil {
            return err
        }

        // Database
        db, err := NewAzureDatabase(ctx, "verticalslice-db", rg.Name, sqlAdminPassword)
        if err != nil {
            return err
        }

        // App Service
        app, err := web.NewWebApp(ctx, "verticalslice-app", &web.WebAppArgs{
            ResourceGroupName: rg.Name,
            ServerFarmId:      pulumi.String("/subscriptions/..."),
            SiteConfig: &web.SiteConfigArgs{
                AppSettings: web.NameValuePairArray{
                    web.NameValuePairArgs{
                        Name:  pulumi.String("ConnectionStrings__DefaultConnection"),
                        Value: db.ConnectionString(),
                    },
                },
            },
        })
        if err != nil {
            return err
        }

        ctx.Export("appUrl", app.DefaultHostName)
        return nil
    })
}