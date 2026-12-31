namespace Yuanjian {
 public static partial class Ui {
    const string Theme=@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style x:Key='KeyboardFocus' TargetType='Control'>
  <Setter Property='Template'><Setter.Value>
   <ControlTemplate TargetType='Control'>
    <Border BorderBrush='@action' CornerRadius='9' BorderThickness='1.5' Margin='-1' IsHitTestVisible='False'/>
   </ControlTemplate>
  </Setter.Value></Setter>
 </Style>
 <Style TargetType='Button'>
  <Setter Property='FocusVisualStyle' Value='{StaticResource KeyboardFocus}'/>
  <Setter Property='Padding' Value='15,8'/><Setter Property='Margin' Value='0,3,8,3'/>
  <Setter Property='Cursor' Value='Hand'/><Setter Property='Background' Value='White'/>
  <Setter Property='Foreground' Value='@ink'/><Setter Property='BorderBrush' Value='#DDDFE9'/>
  <Setter Property='BorderThickness' Value='1'/><Setter Property='FontWeight' Value='Medium'/>
  <Setter Property='HorizontalContentAlignment' Value='Center'/>
  <Setter Property='VerticalContentAlignment' Value='Center'/>
  <Setter Property='Template'><Setter.Value>
   <ControlTemplate TargetType='Button'>
    <Grid>
     <Border x:Name='frame' CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
     <Border x:Name='hover' CornerRadius='9' Background='Transparent'/>
     <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='False'/>
    </Grid>
    <ControlTemplate.Triggers>
     <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Background' Value='#105155BC'/></Trigger>
     <Trigger Property='IsPressed' Value='True'><Setter TargetName='hover' Property='Background' Value='#215155BC'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate>
  </Setter.Value></Setter>
  <Style.Triggers>
   <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='#707381'/><Setter Property='Background' Value='@disabled'/><Setter Property='Cursor' Value='Arrow'/></Trigger>
  </Style.Triggers>
 </Style>
 <Style x:Key='PrimaryButton' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
  <Setter Property='Foreground' Value='White'/><Setter Property='Background' Value='@action'/><Setter Property='BorderBrush' Value='Transparent'/>
  <Setter Property='FontWeight' Value='SemiBold'/>
  <Style.Triggers>
   <Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#41469E'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='#646677'/><Setter Property='Background' Value='#ECEEF5'/></Trigger>
  </Style.Triggers>
 </Style>
 <Style x:Key='GhostButton' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
  <Setter Property='Padding' Value='10,7'/><Setter Property='Margin' Value='0'/>
  <Setter Property='Background' Value='Transparent'/><Setter Property='BorderBrush' Value='Transparent'/>
  <Setter Property='Foreground' Value='@muted'/>
  <Style.Triggers>
   <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='@action'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter Property='Background' Value='Transparent'/></Trigger>
  </Style.Triggers>
 </Style>
 <Style x:Key='LinkButton' TargetType='Button' BasedOn='{StaticResource GhostButton}'>
  <Setter Property='Foreground' Value='@action'/><Setter Property='Padding' Value='8,6'/>
 </Style>
 <Style x:Key='RowButton' TargetType='Button' BasedOn='{StaticResource GhostButton}'>
  <Setter Property='Padding' Value='0'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
  <Setter Property='Foreground' Value='@ink'/><Setter Property='FontWeight' Value='Normal'/>
 </Style>
 <Style x:Key='Input' TargetType='Control'>
  <Setter Property='Padding' Value='12,8'/><Setter Property='BorderBrush' Value='#DADDE6'/>
  <Setter Property='BorderThickness' Value='1'/><Setter Property='Background' Value='White'/>
  <Setter Property='Foreground' Value='@ink'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'><Setter.Value>
   <ControlTemplate TargetType='Control'>
    <Border x:Name='box' Background='{TemplateBinding Background}' CornerRadius='9' BorderThickness='{TemplateBinding BorderThickness}' BorderBrush='{TemplateBinding BorderBrush}'>
     <ScrollViewer x:Name='PART_ContentHost' Focusable='False' HorizontalScrollBarVisibility='Hidden' VerticalScrollBarVisibility='Hidden'/>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#A5A8CE'/></Trigger>
     <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='@action'/></Trigger>
     <Trigger Property='IsEnabled' Value='False'><Setter TargetName='box' Property='Opacity' Value='0.65'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate>
  </Setter.Value></Setter>
 </Style>
 <Style TargetType='TextBox' BasedOn='{StaticResource Input}'>
  <Setter Property='CaretBrush' Value='@brand'/><Setter Property='SelectionBrush' Value='#878BCF'/>
  <Setter Property='SpellCheck.IsEnabled' Value='False'/>
 </Style>
 <Style TargetType='PasswordBox' BasedOn='{StaticResource Input}'/>
 <Style TargetType='ComboBoxItem'>
  <Setter Property='Foreground' Value='@ink'/><Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
   <Border x:Name='item' Background='Transparent' Padding='10,8' CornerRadius='6'>
    <ContentPresenter/>
   </Border>
   <ControlTemplate.Triggers>
    <Trigger Property='IsSelected' Value='True'><Setter TargetName='item' Property='Background' Value='@tint'/></Trigger>
    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='item' Property='Background' Value='#E3E5FA'/></Trigger>
   </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType='ComboBox'>
  <Setter Property='Padding' Value='12,8,32,8'/><Setter Property='Foreground' Value='@action'/>
  <Setter Property='Background' Value='#F8F9FD'/><Setter Property='BorderBrush' Value='#E6E8F1'/>
  <Setter Property='BorderThickness' Value='1'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
   <Grid>
    <Border x:Name='face' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='9'>
     <Grid>
      <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/>
      <Path Stroke='@action' StrokeThickness='1.4' StrokeLineJoin='Round' Data='M0,0 L4,4 8,0' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/>
     </Grid>
    </Border>
    <ToggleButton Background='Transparent' Focusable='False' ClickMode='Press' Cursor='Hand'
        IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}'>
     <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'/></ControlTemplate></ToggleButton.Template>
    </ToggleButton>
    <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' VerticalOffset='4'>
     <Border Background='White' CornerRadius='9' BorderThickness='1' BorderBrush='#CED2E0' Padding='4' MinWidth='{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}'>
      <ScrollViewer MaxHeight='250' VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
     </Border>
    </Popup>
   </Grid>
   <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='Background' Value='#EFF0FB'/></Trigger>
    <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='face' Property='BorderBrush' Value='@action'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='face' Property='Opacity' Value='0.55'/></Trigger>
   </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType='DatePicker'>
  <Setter Property='Foreground' Value='@ink'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='DatePicker'>
   <Grid x:Name='PART_Root'>
    <Border x:Name='date' Background='White' BorderBrush='#DADDE6' BorderThickness='1' CornerRadius='9' Padding='5,1,2,1'>
     <DockPanel>
      <Button x:Name='MonthTrigger' DockPanel.Dock='Right' Style='{StaticResource GhostButton}' Padding='7,6' Margin='0' ToolTip='打开日历'>
       <Path Stroke='@action' StrokeThickness='1.35' StrokeLineJoin='Round' Data='M1,3 H15 V15 H1 Z M1,7 H15 M5,1 V5 M11,1 V5'/>
      </Button>
      <DatePickerTextBox x:Name='PART_TextBox' VerticalAlignment='Center' Background='Transparent' BorderThickness='0' Padding='4,3' Foreground='@ink'>
       <DatePickerTextBox.Template><ControlTemplate TargetType='DatePickerTextBox'><ScrollViewer x:Name='PART_ContentHost' Focusable='False'/></ControlTemplate></DatePickerTextBox.Template>
      </DatePickerTextBox>
     </DockPanel>
    </Border>
    <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' StaysOpen='False'/>
   </Grid>
   <ControlTemplate.Triggers>
    <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='date' Property='BorderBrush' Value='@action'/></Trigger>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='date' Property='BorderBrush' Value='#9297D1'/></Trigger>
   </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='0'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
   <Grid Background='Transparent'>
    <Track x:Name='PART_Track' IsDirectionReversed='True'>
     <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False' Opacity='0'/></Track.DecreaseRepeatButton>
     <Track.Thumb><Thumb MinHeight='24' Margin='3,0,1,0'><Thumb.Template><ControlTemplate TargetType='Thumb'>
      <Border x:Name='rail' CornerRadius='3' Background='#CBD0DF'/>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='rail' Property='Background' Value='#8086CB'/></Trigger></ControlTemplate.Triggers>
     </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
     <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False' Opacity='0'/></Track.IncreaseRepeatButton>
    </Track>
   </Grid>
  </ControlTemplate></Setter.Value></Setter>

 </Style>
 <Style x:Key='Switch' TargetType='CheckBox'>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='FocusVisualStyle' Value='{StaticResource KeyboardFocus}'/>
  <Setter Property='Template'><Setter.Value>
   <ControlTemplate TargetType='CheckBox'>
    <Grid Width='42' Height='36' Background='Transparent'>
     <Border x:Name='track' Width='40' Height='23' CornerRadius='12' Background='#C8CBD5'>
      <Ellipse x:Name='thumb' Width='17' Height='17' HorizontalAlignment='Left' Margin='3,0' Fill='White'/>
     </Border>
    </Grid>
    <ControlTemplate.Triggers>
     <Trigger Property='IsChecked' Value='True'><Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='track' Property='Background' Value='@brand'/></Trigger>
     <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='track' Property='Opacity' Value='0.87'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate>
  </Setter.Value></Setter>
 </Style>
 <Style TargetType='ToolTip'>
  <Setter Property='Background' Value='#30313A'/><Setter Property='Foreground' Value='White'/>
  <Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='10,6'/>
 </Style>
</ResourceDictionary>";
 }
}
